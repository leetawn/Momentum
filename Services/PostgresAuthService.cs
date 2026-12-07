using System.Security.Cryptography;
using Momentum.Models;
using Npgsql;

namespace Momentum.Services;

public sealed class PostgresAuthService : IAuthService
{
    private readonly PostgresDatabase _db;
    private readonly WorkspaceStateNotifier _notifier;
    private readonly ILogger<PostgresAuthService> _logger;

    public PostgresAuthService(
        PostgresDatabase db,
        WorkspaceStateNotifier notifier,
        ILogger<PostgresAuthService> logger)
    {
        _db = db;
        _notifier = notifier;
        _logger = logger;
    }

    public async Task<(bool Succeeded, string? Error, AppUser? User)> AuthenticateAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return (false, "Email and password are required.", null);
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();

        try
        {
            await using var conn = await _db.DataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand("""
                select id, email, full_name, password_hash, daily_goal_minutes, created_at
                from public.app_users
                where email = @email
                limit 1;
                """, conn);
            cmd.Parameters.AddWithValue("email", normalizedEmail);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync())
            {
                return (false, "Invalid email or password.", null);
            }

            var storedHash = reader.GetString(3);
            if (!VerifyPassword(password, storedHash))
            {
                return (false, "Invalid email or password.", null);
            }

            var user = new AppUser
            {
                Id = reader.GetGuid(0),
                Email = reader.GetString(1),
                FullName = reader.GetString(2),
                CreatedAt = reader.GetDateTime(5)
            };
            var dailyGoal = reader.GetInt32(4);
            _notifier.SetCachedDailyGoal(user.Id, dailyGoal);

            return (true, null, user);
        }
        catch (NpgsqlException ex)
        {
            _logger.LogError(ex, "Database error while authenticating user.");
            return (false, "Unable to reach the database right now. Please try again.", null);
        }
    }

    public async Task<(bool Succeeded, string? Error, AppUser? User)> RegisterAsync(
        string fullName,
        string email,
        string password,
        int dailyGoalMinutes = 120)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return (false, "Please enter your name.", null);
        }

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || !email.Contains('.'))
        {
            return (false, "Please enter a valid email address.", null);
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            return (false, "Password must be at least 6 characters.", null);
        }

        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            Email = email.Trim().ToLowerInvariant(),
            FullName = fullName.Trim(),
            CreatedAt = DateTime.UtcNow
        };
        var goal = Math.Clamp(dailyGoalMinutes, 30, 480);
        var passwordHash = HashPassword(password);

        try
        {
            await using var conn = await _db.DataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand("""
                insert into public.app_users (id, email, full_name, password_hash, daily_goal_minutes, created_at)
                values (@id, @email, @fullName, @passwordHash, @dailyGoal, @createdAt);
                """, conn);
            cmd.Parameters.AddWithValue("id", user.Id);
            cmd.Parameters.AddWithValue("email", user.Email);
            cmd.Parameters.AddWithValue("fullName", user.FullName);
            cmd.Parameters.AddWithValue("passwordHash", passwordHash);
            cmd.Parameters.AddWithValue("dailyGoal", goal);
            cmd.Parameters.AddWithValue("createdAt", NpgsqlTypes.NpgsqlDbType.TimestampTz, user.CreatedAt);

            await cmd.ExecuteNonQueryAsync();
            _notifier.SetCachedDailyGoal(user.Id, goal);
            return (true, null, user);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            return (false, "An account with this email already exists.", null);
        }
        catch (NpgsqlException ex)
        {
            _logger.LogError(ex, "Database error while registering new user.");
            return (false, "Unable to reach the database right now. Please try again.", null);
        }
    }

    public async Task<AppUser?> GetUserByIdAsync(Guid userId)
    {
        try
        {
            await using var conn = await _db.DataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand("""
                select id, email, full_name, daily_goal_minutes, created_at
                from public.app_users
                where id = @id
                limit 1;
                """, conn);
            cmd.Parameters.AddWithValue("id", userId);

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            var user = new AppUser
            {
                Id = reader.GetGuid(0),
                Email = reader.GetString(1),
                FullName = reader.GetString(2),
                CreatedAt = reader.GetDateTime(4)
            };
            _notifier.SetCachedDailyGoal(user.Id, reader.GetInt32(3));
            return user;
        }
        catch (NpgsqlException ex)
        {
            _logger.LogWarning(ex, "Database error while loading user profile {UserId}.", userId);
            return null;
        }
    }

    public async Task<AppUser?> UpdateProfileAsync(Guid userId, string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return null;

        try
        {
            await using var conn = await _db.DataSource.OpenConnectionAsync();
            await using var cmd = new NpgsqlCommand("""
                update public.app_users
                set full_name = @fullName
                where id = @id
                returning id, email, full_name, daily_goal_minutes, created_at;
                """, conn);
            cmd.Parameters.AddWithValue("id", userId);
            cmd.Parameters.AddWithValue("fullName", fullName.Trim());

            await using var reader = await cmd.ExecuteReaderAsync();
            if (!await reader.ReadAsync()) return null;

            var user = new AppUser
            {
                Id = reader.GetGuid(0),
                Email = reader.GetString(1),
                FullName = reader.GetString(2),
                CreatedAt = reader.GetDateTime(4)
            };
            _notifier.SetCachedDailyGoal(user.Id, reader.GetInt32(3));
            return user;
        }
        catch (NpgsqlException ex)
        {
            _logger.LogError(ex, "Database error while updating user profile {UserId}.", userId);
            return null;
        }
    }

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string password, string storedHash)
    {
        var parts = storedHash.Split('.');
        if (parts.Length != 2) return false;

        var salt = Convert.FromBase64String(parts[0]);
        var expectedHash = Convert.FromBase64String(parts[1]);
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 100_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }
}
