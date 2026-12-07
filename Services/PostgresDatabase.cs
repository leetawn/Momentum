using System.Net.Sockets;
using System.Text.RegularExpressions;
using Npgsql;

namespace Momentum.Services;

public sealed partial class PostgresDatabase : IAsyncDisposable
{
    private readonly string _rawConnectionString;
    private readonly ILogger<PostgresDatabase> _logger;
    private NpgsqlDataSource? _dataSource;

    public NpgsqlDataSource DataSource =>
        _dataSource ?? throw new InvalidOperationException("PostgresDatabase has not been initialized.");

    public PostgresDatabase(IConfiguration configuration, ILogger<PostgresDatabase> logger)
    {
        _logger = logger;
        _rawConnectionString = configuration.GetConnectionString("Supabase")
            ?? configuration["SUPABASE_DB_URL"]
            ?? throw new InvalidOperationException("No Supabase Postgres connection string is configured.");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var baseBuilder = ParseConnectionString(_rawConnectionString);
        var resolvedBuilder = await ResolveReachableBuilderAsync(baseBuilder, cancellationToken);

        _dataSource = new NpgsqlDataSourceBuilder(resolvedBuilder.ConnectionString).Build();
        await EnsureSchemaAsync(cancellationToken);
    }

    private async Task<NpgsqlConnectionStringBuilder> ResolveReachableBuilderAsync(
        NpgsqlConnectionStringBuilder primary,
        CancellationToken cancellationToken)
    {
        var directProbe = new NpgsqlConnectionStringBuilder(primary.ConnectionString)
        {
            Timeout = 3
        };

        try
        {
            await using var conn = new NpgsqlConnection(directProbe.ConnectionString);
            await conn.OpenAsync(cancellationToken);
            _logger.LogInformation("Connected to Postgres at {Host}:{Port}.", primary.Host, primary.Port);
            return primary;
        }
        catch (Exception ex) when (
            ex is not PostgresException { SqlState: PostgresErrorCodes.InvalidPassword }
            && (ex is NpgsqlException or TimeoutException or SocketException))
        {
            var match = SupabaseDirectHostRegex().Match(primary.Host ?? string.Empty);
            if (!match.Success)
            {
                throw;
            }

            var projectRef = match.Groups[1].Value;
            var baseUser = string.IsNullOrWhiteSpace(primary.Username) ? "postgres" : primary.Username;
            var poolerHosts = new[]
            {
                "aws-1-ap-southeast-1.pooler.supabase.com",
                "aws-0-ap-southeast-1.pooler.supabase.com"
            };

            foreach (var poolerHost in poolerHosts)
            {
                var candidate = new NpgsqlConnectionStringBuilder(primary.ConnectionString)
                {
                    Host = poolerHost,
                    Port = 5432,
                    Username = baseUser.Contains('.') ? baseUser : $"{baseUser}.{projectRef}",
                    Timeout = 6
                };

                try
                {
                    await using var poolConn = new NpgsqlConnection(candidate.ConnectionString);
                    await poolConn.OpenAsync(cancellationToken);
                    _logger.LogInformation(
                        "Direct IPv6 host unreachable; connected via Supabase IPv4 pooler {Host}:{Port}.",
                        poolerHost,
                        candidate.Port);

                    candidate.Timeout = primary.Timeout;
                    return candidate;
                }
                catch
                {
                    // Try next Supavisor region host.
                }
            }

            throw;
        }
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        await using var conn = await DataSource.OpenConnectionAsync(cancellationToken);

        bool hasAppUsers;
        bool hasTasks;
        await using (var checkCmd = new NpgsqlCommand("""
            select to_regclass('public.app_users') is not null,
                   to_regclass('public.tasks') is not null;
            """, conn))
        await using (var reader = await checkCmd.ExecuteReaderAsync(cancellationToken))
        {
            await reader.ReadAsync(cancellationToken);
            hasAppUsers = reader.GetBoolean(0);
            hasTasks = reader.GetBoolean(1);
        }

        // Replace an earlier unpopulated auth.users-linked schema cleanly if no app_users table exists yet.
        if (!hasAppUsers && hasTasks)
        {
            await using var countCmd = new NpgsqlCommand("select count(*) from public.tasks;", conn);
            var existingRows = Convert.ToInt64(await countCmd.ExecuteScalarAsync(cancellationToken));
            if (existingRows == 0)
            {
                await using var resetCmd = new NpgsqlCommand("""
                    drop table if exists public.subtasks cascade;
                    drop table if exists public.focus_sessions cascade;
                    drop table if exists public.tasks cascade;
                    """, conn);
                await resetCmd.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using var schemaCmd = new NpgsqlCommand("""
            create table if not exists public.app_users (
                id uuid primary key,
                email text not null unique,
                full_name text not null default '',
                password_hash text not null,
                daily_goal_minutes integer not null default 120 check (daily_goal_minutes between 30 and 480),
                created_at timestamptz not null default now()
            );

            create table if not exists public.tasks (
                id uuid primary key,
                user_id uuid not null references public.app_users (id) on delete cascade,
                title text not null,
                description text not null default '',
                energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
                estimated_minutes integer not null default 30 check (estimated_minutes between 1 and 480),
                mental_effort smallint not null default 2 check (mental_effort in (1, 2, 3)),
                category text not null default 'Work',
                is_completed boolean not null default false,
                focus_minutes_spent integer not null default 0,
                due_date date null,
                created_at timestamptz not null default now(),
                completed_at timestamptz null
            );

            create index if not exists idx_tasks_user_completed on public.tasks (user_id, is_completed);

            create table if not exists public.subtasks (
                id uuid primary key,
                task_id uuid not null references public.tasks (id) on delete cascade,
                user_id uuid not null references public.app_users (id) on delete cascade,
                title text not null,
                is_completed boolean not null default false,
                sort_order integer not null default 0
            );

            create index if not exists idx_subtasks_task on public.subtasks (task_id);

            create table if not exists public.focus_sessions (
                id uuid primary key,
                user_id uuid not null references public.app_users (id) on delete cascade,
                task_id uuid null references public.tasks (id) on delete set null,
                task_title text not null,
                duration_minutes integer not null check (duration_minutes > 0),
                energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
                is_break boolean not null default false,
                completed_at timestamptz not null default now()
            );

            create index if not exists idx_focus_sessions_user_date on public.focus_sessions (user_id, completed_at desc);

            create table if not exists public.saved_playlists (
                id uuid primary key,
                user_id uuid not null references public.app_users (id) on delete cascade,
                name text not null,
                spotify_embed_url text not null,
                energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
                created_at timestamptz not null default now()
            );

            create index if not exists idx_saved_playlists_user on public.saved_playlists (user_id, created_at desc);

            create table if not exists public.energy_checkins (
                id uuid primary key,
                user_id uuid not null references public.app_users (id) on delete cascade,
                energy_level smallint not null default 2 check (energy_level in (1, 2, 3)),
                note text not null default '',
                recorded_at timestamptz not null default now()
            );

            create index if not exists idx_energy_checkins_user_date on public.energy_checkins (user_id, recorded_at desc);

            alter table public.app_users enable row level security;
            alter table public.tasks enable row level security;
            alter table public.subtasks enable row level security;
            alter table public.focus_sessions enable row level security;
            alter table public.saved_playlists enable row level security;
            alter table public.energy_checkins enable row level security;

            do $$
            begin
                if exists (select 1 from pg_roles where rolname = 'anon') then
                    revoke all on table public.app_users from anon;
                end if;
                if exists (select 1 from pg_roles where rolname = 'authenticated') then
                    revoke all on table public.app_users from authenticated;
                end if;
            end
            $$;

            drop policy if exists "app_users_select_own" on public.app_users;
            create policy "app_users_select_own"
                on public.app_users for select
                using (id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

            drop policy if exists "app_users_update_own" on public.app_users;
            create policy "app_users_update_own"
                on public.app_users for update
                using (id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
                with check (id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

            drop policy if exists "tasks_manage_own" on public.tasks;
            create policy "tasks_manage_own"
                on public.tasks for all
                using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
                with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

            drop policy if exists "subtasks_manage_own" on public.subtasks;
            create policy "subtasks_manage_own"
                on public.subtasks for all
                using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
                with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

            drop policy if exists "focus_sessions_manage_own" on public.focus_sessions;
            create policy "focus_sessions_manage_own"
                on public.focus_sessions for all
                using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
                with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

            drop policy if exists "saved_playlists_manage_own" on public.saved_playlists;
            create policy "saved_playlists_manage_own"
                on public.saved_playlists for all
                using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
                with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));

            drop policy if exists "energy_checkins_manage_own" on public.energy_checkins;
            create policy "energy_checkins_manage_own"
                on public.energy_checkins for all
                using (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid))
                with check (user_id = coalesce(auth.uid(), nullif(current_setting('app.current_user_id', true), '')::uuid));
            """, conn);

        await schemaCmd.ExecuteNonQueryAsync(cancellationToken);
    }

    private static NpgsqlConnectionStringBuilder ParseConnectionString(string raw)
    {
        var trimmed = raw.Trim();
        if (!trimmed.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !trimmed.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return new NpgsqlConnectionStringBuilder(trimmed)
            {
                SslMode = SslMode.Require,
                Timeout = 10,
                KeepAlive = 30,
                MaxPoolSize = 20
            };
        }

        var uri = new Uri(trimmed);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.Trim('/');

        return new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = string.IsNullOrWhiteSpace(database) ? "postgres" : database,
            Username = username,
            Password = password,
            SslMode = SslMode.Require,
            Timeout = 10,
            KeepAlive = 30,
            MaxPoolSize = 20
        };
    }

    [GeneratedRegex("^db\\.([a-z0-9]+)\\.supabase\\.co$", RegexOptions.IgnoreCase)]
    private static partial Regex SupabaseDirectHostRegex();

    public async ValueTask DisposeAsync()
    {
        if (_dataSource is not null)
        {
            await _dataSource.DisposeAsync();
        }
    }
}
