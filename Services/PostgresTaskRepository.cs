using Momentum.Models;
using Npgsql;
using NpgsqlTypes;

namespace Momentum.Services;

public sealed class PostgresTaskRepository : ITaskRepository, IDisposable
{
    private readonly PostgresDatabase _db;
    private readonly CurrentUserService _currentUser;
    private readonly WorkspaceStateNotifier _notifier;

    public event Action? OnDataChanged;

    public int DailyGoalMinutes => _notifier.GetDailyGoal(_currentUser.CachedUserId);

    public PostgresTaskRepository(
        PostgresDatabase db,
        CurrentUserService currentUser,
        WorkspaceStateNotifier notifier)
    {
        _db = db;
        _currentUser = currentUser;
        _notifier = notifier;
        _notifier.OnUserDataChanged += HandleUserDataChanged;
    }

    public async Task SetDailyGoalMinutesAsync(int minutes)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return;

        var clamped = Math.Clamp(minutes, 30, 480);
        _notifier.SetCachedDailyGoal(userId.Value, clamped);
        _notifier.Notify(userId.Value);

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            update public.app_users
            set daily_goal_minutes = @minutes
            where id = @userId;
            """, conn);
        cmd.Parameters.AddWithValue("minutes", clamped);
        cmd.Parameters.AddWithValue("userId", userId.Value);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<IReadOnlyList<TaskItem>> GetTasksAsync()
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return [];

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await SyncDailyGoalAsync(conn, userId.Value);

        var tasks = new List<TaskItem>();
        var byId = new Dictionary<Guid, TaskItem>();

        await using (var cmd = new NpgsqlCommand("""
            select id, user_id, title, description, energy_level, estimated_minutes,
                   mental_effort, category, is_completed, focus_minutes_spent,
                   due_date, created_at, completed_at
            from public.tasks
            where user_id = @userId
            order by created_at desc;
            """, conn))
        {
            cmd.Parameters.AddWithValue("userId", userId.Value);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                var task = ReadTask(reader);
                tasks.Add(task);
                byId[task.Id] = task;
            }
        }

        if (tasks.Count > 0)
        {
            await using var subCmd = new NpgsqlCommand("""
                select id, task_id, title, is_completed
                from public.subtasks
                where user_id = @userId
                order by sort_order, id;
                """, conn);
            subCmd.Parameters.AddWithValue("userId", userId.Value);
            await using var subReader = await subCmd.ExecuteReaderAsync();
            while (await subReader.ReadAsync())
            {
                var taskId = subReader.GetGuid(1);
                if (byId.TryGetValue(taskId, out var parent))
                {
                    parent.Subtasks.Add(new SubtaskItem
                    {
                        Id = subReader.GetGuid(0),
                        Title = subReader.GetString(2),
                        IsCompleted = subReader.GetBoolean(3)
                    });
                }
            }
        }

        return tasks;
    }

    public async Task<TaskItem?> GetTaskByIdAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return null;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        TaskItem? task = null;

        await using (var cmd = new NpgsqlCommand("""
            select id, user_id, title, description, energy_level, estimated_minutes,
                   mental_effort, category, is_completed, focus_minutes_spent,
                   due_date, created_at, completed_at
            from public.tasks
            where id = @id and user_id = @userId
            limit 1;
            """, conn))
        {
            cmd.Parameters.AddWithValue("id", id);
            cmd.Parameters.AddWithValue("userId", userId.Value);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                task = ReadTask(reader);
            }
        }

        if (task is null) return null;

        await using (var subCmd = new NpgsqlCommand("""
            select id, title, is_completed
            from public.subtasks
            where task_id = @taskId and user_id = @userId
            order by sort_order, id;
            """, conn))
        {
            subCmd.Parameters.AddWithValue("taskId", task.Id);
            subCmd.Parameters.AddWithValue("userId", userId.Value);
            await using var subReader = await subCmd.ExecuteReaderAsync();
            while (await subReader.ReadAsync())
            {
                task.Subtasks.Add(new SubtaskItem
                {
                    Id = subReader.GetGuid(0),
                    Title = subReader.GetString(1),
                    IsCompleted = subReader.GetBoolean(2)
                });
            }
        }

        return task;
    }

    public async Task<TaskItem> AddTaskAsync(TaskItem task)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return task;

        var copy = task.Clone();
        copy.Id = copy.Id == Guid.Empty ? Guid.NewGuid() : copy.Id;
        copy.UserId = userId.Value;
        copy.CreatedAt = DateTime.Now;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var tx = await conn.BeginTransactionAsync();

        await using (var cmd = new NpgsqlCommand("""
            insert into public.tasks (
                id, user_id, title, description, energy_level, estimated_minutes,
                mental_effort, category, is_completed, focus_minutes_spent,
                due_date, created_at, completed_at
            )
            values (
                @id, @userId, @title, @description, @energyLevel, @estimatedMinutes,
                @mentalEffort, @category, @isCompleted, @focusMinutesSpent,
                @dueDate, @createdAt, @completedAt
            );
            """, conn, tx))
        {
            BindTaskParameters(cmd, copy);
            await cmd.ExecuteNonQueryAsync();
        }

        await InsertSubtasksAsync(conn, tx, copy.Id, userId.Value, copy.Subtasks);
        await tx.CommitAsync();

        _notifier.Notify(userId.Value);
        return copy.Clone();
    }

    public async Task<TaskItem> UpdateTaskAsync(TaskItem task)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return task;

        var copy = task.Clone();
        copy.UserId = userId.Value;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var tx = await conn.BeginTransactionAsync();

        await using (var cmd = new NpgsqlCommand("""
            update public.tasks
            set title = @title,
                description = @description,
                energy_level = @energyLevel,
                estimated_minutes = @estimatedMinutes,
                mental_effort = @mentalEffort,
                category = @category,
                is_completed = @isCompleted,
                focus_minutes_spent = @focusMinutesSpent,
                due_date = @dueDate,
                completed_at = @completedAt
            where id = @id and user_id = @userId;
            """, conn, tx))
        {
            BindTaskParameters(cmd, copy);
            await cmd.ExecuteNonQueryAsync();
        }

        await using (var delCmd = new NpgsqlCommand("""
            delete from public.subtasks
            where task_id = @taskId and user_id = @userId;
            """, conn, tx))
        {
            delCmd.Parameters.AddWithValue("taskId", copy.Id);
            delCmd.Parameters.AddWithValue("userId", userId.Value);
            await delCmd.ExecuteNonQueryAsync();
        }

        await InsertSubtasksAsync(conn, tx, copy.Id, userId.Value, copy.Subtasks);
        await tx.CommitAsync();

        _notifier.Notify(userId.Value);
        return copy.Clone();
    }

    public async Task DeleteTaskAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            delete from public.tasks
            where id = @id and user_id = @userId;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("userId", userId.Value);

        var rows = await cmd.ExecuteNonQueryAsync();
        if (rows > 0)
        {
            _notifier.Notify(userId.Value);
        }
    }

    public async Task<TaskItem?> ToggleCompleteAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return null;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            update public.tasks
            set is_completed = not is_completed,
                completed_at = case when not is_completed then now() else null end
            where id = @id and user_id = @userId;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("userId", userId.Value);

        var rows = await cmd.ExecuteNonQueryAsync();
        if (rows == 0) return null;

        _notifier.Notify(userId.Value);
        return await GetTaskByIdAsync(id);
    }

    public async Task ToggleSubtaskAsync(Guid taskId, Guid subtaskId)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            update public.subtasks
            set is_completed = not is_completed
            where id = @subtaskId and task_id = @taskId and user_id = @userId;
            """, conn);
        cmd.Parameters.AddWithValue("subtaskId", subtaskId);
        cmd.Parameters.AddWithValue("taskId", taskId);
        cmd.Parameters.AddWithValue("userId", userId.Value);

        var rows = await cmd.ExecuteNonQueryAsync();
        if (rows > 0)
        {
            _notifier.Notify(userId.Value);
        }
    }

    public async Task AddSubtaskAsync(Guid taskId, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return;

        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            insert into public.subtasks (id, task_id, user_id, title, is_completed, sort_order)
            select @id, @taskId, @userId, @title, false, coalesce(max(sort_order), -1) + 1
            from public.subtasks
            where task_id = @taskId and user_id = @userId;
            """, conn);
        cmd.Parameters.AddWithValue("id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("taskId", taskId);
        cmd.Parameters.AddWithValue("userId", userId.Value);
        cmd.Parameters.AddWithValue("title", title.Trim());

        await cmd.ExecuteNonQueryAsync();
        _notifier.Notify(userId.Value);
    }

    public async Task<IReadOnlyList<FocusSession>> GetTodayFocusSessionsAsync()
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return [];

        var todayLocal = DateTime.Today;
        var tomorrowLocal = todayLocal.AddDays(1);
        return await QueryFocusSessionsAsync(userId.Value, todayLocal, tomorrowLocal);
    }

    public async Task<IReadOnlyList<FocusSession>> GetRecentFocusSessionsAsync(int days = 7)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return [];

        var startLocal = DateTime.Today.AddDays(-(Math.Max(1, days) - 1));
        var endLocal = DateTime.Today.AddDays(1);
        return await QueryFocusSessionsAsync(userId.Value, startLocal, endLocal);
    }

    public async Task<FocusSession> LogFocusSessionAsync(FocusSession session)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return session;

        session.Id = session.Id == Guid.Empty ? Guid.NewGuid() : session.Id;
        session.UserId = userId.Value;
        session.CompletedAt = DateTime.Now;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var tx = await conn.BeginTransactionAsync();

        await using (var cmd = new NpgsqlCommand("""
            insert into public.focus_sessions (
                id, user_id, task_id, task_title, duration_minutes, energy_level, is_break, completed_at
            )
            values (
                @id, @userId, @taskId, @taskTitle, @durationMinutes, @energyLevel, @isBreak, @completedAt
            );
            """, conn, tx))
        {
            cmd.Parameters.AddWithValue("id", session.Id);
            cmd.Parameters.AddWithValue("userId", userId.Value);
            cmd.Parameters.AddWithValue("taskId", NpgsqlDbType.Uuid, session.TaskId.HasValue ? session.TaskId.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("taskTitle", session.TaskTitle);
            cmd.Parameters.AddWithValue("durationMinutes", session.DurationMinutes);
            cmd.Parameters.AddWithValue("energyLevel", NpgsqlDbType.Smallint, (short)session.EnergyLevel);
            cmd.Parameters.AddWithValue("isBreak", session.IsBreak);
            cmd.Parameters.AddWithValue("completedAt", NpgsqlDbType.TimestampTz, ToUtc(session.CompletedAt));
            await cmd.ExecuteNonQueryAsync();
        }

        if (!session.IsBreak && session.TaskId.HasValue)
        {
            await using var taskCmd = new NpgsqlCommand("""
                update public.tasks
                set focus_minutes_spent = focus_minutes_spent + @minutes
                where id = @taskId and user_id = @userId;
                """, conn, tx);
            taskCmd.Parameters.AddWithValue("minutes", session.DurationMinutes);
            taskCmd.Parameters.AddWithValue("taskId", session.TaskId.Value);
            taskCmd.Parameters.AddWithValue("userId", userId.Value);
            await taskCmd.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
        _notifier.Notify(userId.Value);
        return session;
    }

    public async Task<IReadOnlyList<SavedPlaylist>> GetSavedPlaylistsAsync()
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return [];

        var list = new List<SavedPlaylist>();
        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            select id, user_id, name, spotify_embed_url, energy_level, created_at
            from public.saved_playlists
            where user_id = @userId
            order by created_at desc;
            """, conn);
        cmd.Parameters.AddWithValue("userId", userId.Value);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new SavedPlaylist
            {
                Id = reader.GetGuid(0),
                UserId = reader.GetGuid(1),
                Name = reader.GetString(2),
                SpotifyEmbedUrl = reader.GetString(3),
                EnergyLevel = (EnergyLevel)reader.GetInt16(4),
                CreatedAt = reader.GetDateTime(5).ToLocalTime()
            });
        }

        return list;
    }

    public async Task<SavedPlaylist> AddSavedPlaylistAsync(SavedPlaylist playlist)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return playlist;

        var entry = new SavedPlaylist
        {
            Id = playlist.Id == Guid.Empty ? Guid.NewGuid() : playlist.Id,
            UserId = userId.Value,
            Name = playlist.Name.Trim(),
            SpotifyEmbedUrl = playlist.SpotifyEmbedUrl.Trim(),
            EnergyLevel = playlist.EnergyLevel,
            CreatedAt = DateTime.Now
        };

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            insert into public.saved_playlists (id, user_id, name, spotify_embed_url, energy_level, created_at)
            values (@id, @userId, @name, @url, @energyLevel, @createdAt);
            """, conn);
        cmd.Parameters.AddWithValue("id", entry.Id);
        cmd.Parameters.AddWithValue("userId", entry.UserId);
        cmd.Parameters.AddWithValue("name", entry.Name);
        cmd.Parameters.AddWithValue("url", entry.SpotifyEmbedUrl);
        cmd.Parameters.AddWithValue("energyLevel", NpgsqlDbType.Smallint, (short)entry.EnergyLevel);
        cmd.Parameters.AddWithValue("createdAt", NpgsqlDbType.TimestampTz, ToUtc(entry.CreatedAt));
        await cmd.ExecuteNonQueryAsync();

        _notifier.Notify(userId.Value);
        return entry;
    }

    public async Task DeleteSavedPlaylistAsync(Guid id)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            delete from public.saved_playlists
            where id = @id and user_id = @userId;
            """, conn);
        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("userId", userId.Value);

        if (await cmd.ExecuteNonQueryAsync() > 0)
        {
            _notifier.Notify(userId.Value);
        }
    }

    public async Task<IReadOnlyList<EnergyCheckInEntry>> GetRecentEnergyCheckInsAsync(int days = 7)
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return [];

        var startLocal = DateTime.Today.AddDays(-(Math.Max(1, days) - 1));
        var endLocal = DateTime.Today.AddDays(1);
        var list = new List<EnergyCheckInEntry>();

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            select id, user_id, energy_level, note, recorded_at
            from public.energy_checkins
            where user_id = @userId
              and recorded_at >= @startUtc
              and recorded_at < @endUtc
            order by recorded_at desc;
            """, conn);
        cmd.Parameters.AddWithValue("userId", userId.Value);
        cmd.Parameters.AddWithValue("startUtc", NpgsqlDbType.TimestampTz, ToUtc(startLocal));
        cmd.Parameters.AddWithValue("endUtc", NpgsqlDbType.TimestampTz, ToUtc(endLocal));

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new EnergyCheckInEntry
            {
                Id = reader.GetGuid(0),
                UserId = reader.GetGuid(1),
                EnergyLevel = (EnergyLevel)reader.GetInt16(2),
                Note = reader.GetString(3),
                RecordedAt = reader.GetDateTime(4).ToLocalTime()
            });
        }

        return list;
    }

    public async Task<EnergyCheckInEntry> LogEnergyCheckInAsync(EnergyLevel level, string note = "")
    {
        var userId = await _currentUser.GetUserIdAsync();
        var entry = new EnergyCheckInEntry
        {
            Id = Guid.NewGuid(),
            UserId = userId ?? Guid.Empty,
            EnergyLevel = level,
            Note = note.Trim(),
            RecordedAt = DateTime.Now
        };
        if (!userId.HasValue) return entry;

        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            insert into public.energy_checkins (id, user_id, energy_level, note, recorded_at)
            values (@id, @userId, @energyLevel, @note, @recordedAt);
            """, conn);
        cmd.Parameters.AddWithValue("id", entry.Id);
        cmd.Parameters.AddWithValue("userId", entry.UserId);
        cmd.Parameters.AddWithValue("energyLevel", NpgsqlDbType.Smallint, (short)entry.EnergyLevel);
        cmd.Parameters.AddWithValue("note", entry.Note);
        cmd.Parameters.AddWithValue("recordedAt", NpgsqlDbType.TimestampTz, ToUtc(entry.RecordedAt));
        await cmd.ExecuteNonQueryAsync();

        _notifier.Notify(userId.Value);
        return entry;
    }

    public async Task<int> RollOverdueTasksToTodayAsync()
    {
        var userId = await _currentUser.GetUserIdAsync();
        if (!userId.HasValue) return 0;

        var today = DateOnly.FromDateTime(DateTime.Today);
        await using var conn = await OpenUserConnectionAsync(userId.Value);
        await using var cmd = new NpgsqlCommand("""
            update public.tasks
            set due_date = @today
            where user_id = @userId
              and is_completed = false
              and due_date is not null
              and due_date < @today;
            """, conn);
        cmd.Parameters.AddWithValue("today", NpgsqlDbType.Date, today);
        cmd.Parameters.AddWithValue("userId", userId.Value);

        var rows = await cmd.ExecuteNonQueryAsync();
        if (rows > 0)
        {
            _notifier.Notify(userId.Value);
        }

        return rows;
    }

    private async Task<IReadOnlyList<FocusSession>> QueryFocusSessionsAsync(
        Guid userId,
        DateTime startLocal,
        DateTime endExclusiveLocal)
    {
        var list = new List<FocusSession>();

        await using var conn = await OpenUserConnectionAsync(userId);
        await using var cmd = new NpgsqlCommand("""
            select id, user_id, task_id, task_title, duration_minutes, energy_level, is_break, completed_at
            from public.focus_sessions
            where user_id = @userId
              and is_break = false
              and completed_at >= @startUtc
              and completed_at < @endUtc
            order by completed_at asc;
            """, conn);
        cmd.Parameters.AddWithValue("userId", userId);
        cmd.Parameters.AddWithValue("startUtc", NpgsqlDbType.TimestampTz, ToUtc(startLocal));
        cmd.Parameters.AddWithValue("endUtc", NpgsqlDbType.TimestampTz, ToUtc(endExclusiveLocal));

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new FocusSession
            {
                Id = reader.GetGuid(0),
                UserId = reader.GetGuid(1),
                TaskId = reader.IsDBNull(2) ? null : reader.GetGuid(2),
                TaskTitle = reader.GetString(3),
                DurationMinutes = reader.GetInt32(4),
                EnergyLevel = (EnergyLevel)reader.GetInt16(5),
                IsBreak = reader.GetBoolean(6),
                CompletedAt = reader.GetDateTime(7).ToLocalTime()
            });
        }

        return list;
    }

    private async Task<NpgsqlConnection> OpenUserConnectionAsync(Guid userId)
    {
        var conn = await _db.DataSource.OpenConnectionAsync();
        try
        {
            await using var cmd = new NpgsqlCommand(
                "select set_config('app.current_user_id', @userId, false);",
                conn);
            cmd.Parameters.AddWithValue("userId", userId.ToString());
            await cmd.ExecuteNonQueryAsync();
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }

    private async Task SyncDailyGoalAsync(NpgsqlConnection conn, Guid userId)
    {
        await using var cmd = new NpgsqlCommand("""
            select daily_goal_minutes
            from public.app_users
            where id = @userId
            limit 1;
            """, conn);
        cmd.Parameters.AddWithValue("userId", userId);

        var scalar = await cmd.ExecuteScalarAsync();
        if (scalar is int goal)
        {
            _notifier.SetCachedDailyGoal(userId, goal);
        }
    }

    private static async Task InsertSubtasksAsync(
        NpgsqlConnection conn,
        NpgsqlTransaction tx,
        Guid taskId,
        Guid userId,
        List<SubtaskItem> subtasks)
    {
        for (var i = 0; i < subtasks.Count; i++)
        {
            var sub = subtasks[i];
            if (sub.Id == Guid.Empty) sub.Id = Guid.NewGuid();

            await using var cmd = new NpgsqlCommand("""
                insert into public.subtasks (id, task_id, user_id, title, is_completed, sort_order)
                values (@id, @taskId, @userId, @title, @isCompleted, @sortOrder);
                """, conn, tx);
            cmd.Parameters.AddWithValue("id", sub.Id);
            cmd.Parameters.AddWithValue("taskId", taskId);
            cmd.Parameters.AddWithValue("userId", userId);
            cmd.Parameters.AddWithValue("title", sub.Title);
            cmd.Parameters.AddWithValue("isCompleted", sub.IsCompleted);
            cmd.Parameters.AddWithValue("sortOrder", i);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    private static void BindTaskParameters(NpgsqlCommand cmd, TaskItem task)
    {
        cmd.Parameters.AddWithValue("id", task.Id);
        cmd.Parameters.AddWithValue("userId", task.UserId);
        cmd.Parameters.AddWithValue("title", task.Title);
        cmd.Parameters.AddWithValue("description", task.Description ?? string.Empty);
        cmd.Parameters.AddWithValue("energyLevel", NpgsqlDbType.Smallint, (short)task.EnergyLevel);
        cmd.Parameters.AddWithValue("estimatedMinutes", task.EstimatedMinutes);
        cmd.Parameters.AddWithValue("mentalEffort", NpgsqlDbType.Smallint, (short)task.MentalEffort);
        cmd.Parameters.AddWithValue("category", task.Category.ToString());
        cmd.Parameters.AddWithValue("isCompleted", task.IsCompleted);
        cmd.Parameters.AddWithValue("focusMinutesSpent", task.FocusMinutesSpent);
        cmd.Parameters.AddWithValue(
            "dueDate",
            NpgsqlDbType.Date,
            task.DueDate.HasValue ? DateOnly.FromDateTime(task.DueDate.Value) : DBNull.Value);
        cmd.Parameters.AddWithValue("createdAt", NpgsqlDbType.TimestampTz, ToUtc(task.CreatedAt));
        cmd.Parameters.AddWithValue(
            "completedAt",
            NpgsqlDbType.TimestampTz,
            task.CompletedAt.HasValue ? ToUtc(task.CompletedAt.Value) : DBNull.Value);
    }

    private static TaskItem ReadTask(NpgsqlDataReader reader)
    {
        var categoryText = reader.GetString(7);
        var category = Enum.TryParse<TaskCategory>(categoryText, out var parsed)
            ? parsed
            : TaskCategory.Work;

        DateTime? dueDate = reader.IsDBNull(10)
            ? null
            : reader.GetFieldValue<DateOnly>(10).ToDateTime(TimeOnly.MinValue);

        DateTime? completedAt = reader.IsDBNull(12)
            ? null
            : reader.GetDateTime(12).ToLocalTime();

        return new TaskItem
        {
            Id = reader.GetGuid(0),
            UserId = reader.GetGuid(1),
            Title = reader.GetString(2),
            Description = reader.GetString(3),
            EnergyLevel = (EnergyLevel)reader.GetInt16(4),
            EstimatedMinutes = reader.GetInt32(5),
            MentalEffort = (MentalEffort)reader.GetInt16(6),
            Category = category,
            IsCompleted = reader.GetBoolean(8),
            FocusMinutesSpent = reader.GetInt32(9),
            DueDate = dueDate,
            CreatedAt = reader.GetDateTime(11).ToLocalTime(),
            CompletedAt = completedAt
        };
    }

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime()
    };

    private void HandleUserDataChanged(Guid changedUserId)
    {
        if (_currentUser.CachedUserId == changedUserId)
        {
            OnDataChanged?.Invoke();
        }
    }

    public void Dispose()
    {
        _notifier.OnUserDataChanged -= HandleUserDataChanged;
    }
}
