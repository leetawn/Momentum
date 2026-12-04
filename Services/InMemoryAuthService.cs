using System.Security.Cryptography;
using Momentum.Models;

namespace Momentum.Services;

public class InMemoryAuthService : IAuthService
{
    public static readonly Guid DemoUserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly Lock _lock = new();
    private readonly List<UserRecord> _users = [];
    private readonly InMemoryDataStore _dataStore;
    private readonly IConfiguration _configuration;

    public bool IsSupabaseConfigured =>
        !string.IsNullOrWhiteSpace(_configuration["Supabase:Url"]) &&
        !string.IsNullOrWhiteSpace(_configuration["Supabase:AnonKey"]);

    public InMemoryAuthService(InMemoryDataStore dataStore, IConfiguration configuration)
    {
        _dataStore = dataStore;
        _configuration = configuration;

        var demoUser = new AppUser
        {
            Id = DemoUserId,
            Email = "demo@momentum.app",
            FullName = "Alex Morgan",
            CreatedAt = DateTime.UtcNow.AddDays(-14)
        };
        _users.Add(new UserRecord(demoUser, HashPassword("momentum123")));
    }

    public Task<(bool Succeeded, string? Error, AppUser? User)> AuthenticateAsync(string email, string password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return Task.FromResult<(bool, string?, AppUser?)>((false, "Email and password are required.", null));
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();

        lock (_lock)
        {
            var match = _users.FirstOrDefault(u => u.User.Email == normalizedEmail);
            if (match is null || !VerifyPassword(password, match.PasswordHash))
            {
                return Task.FromResult<(bool, string?, AppUser?)>((false, "Invalid email or password.", null));
            }

            return Task.FromResult<(bool, string?, AppUser?)>((true, null, CloneUser(match.User)));
        }
    }

    public Task<(bool Succeeded, string? Error, AppUser? User)> RegisterAsync(string fullName, string email, string password)
    {
        if (string.IsNullOrWhiteSpace(fullName))
        {
            return Task.FromResult<(bool, string?, AppUser?)>((false, "Please enter your name.", null));
        }

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || !email.Contains('.'))
        {
            return Task.FromResult<(bool, string?, AppUser?)>((false, "Please enter a valid email address.", null));
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < 6)
        {
            return Task.FromResult<(bool, string?, AppUser?)>((false, "Password must be at least 6 characters.", null));
        }

        var normalizedEmail = email.Trim().ToLowerInvariant();
        AppUser created;

        lock (_lock)
        {
            if (_users.Any(u => u.User.Email == normalizedEmail))
            {
                return Task.FromResult<(bool, string?, AppUser?)>((false, "An account with this email already exists.", null));
            }

            created = new AppUser
            {
                Id = Guid.NewGuid(),
                Email = normalizedEmail,
                FullName = fullName.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            _users.Add(new UserRecord(created, HashPassword(password)));
        }

        _dataStore.SeedStarterTasksForUser(created.Id);
        return Task.FromResult<(bool, string?, AppUser?)>((true, null, CloneUser(created)));
    }

    public Task<AppUser> GetDemoUserAsync()
    {
        lock (_lock)
        {
            var demo = _users.First(u => u.User.Id == DemoUserId);
            return Task.FromResult(CloneUser(demo.User));
        }
    }

    public Task<AppUser?> GetUserByIdAsync(Guid userId)
    {
        lock (_lock)
        {
            var match = _users.FirstOrDefault(u => u.User.Id == userId);
            return Task.FromResult(match is null ? null : CloneUser(match.User));
        }
    }

    public Task<AppUser?> UpdateProfileAsync(Guid userId, string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return Task.FromResult<AppUser?>(null);

        lock (_lock)
        {
            var match = _users.FirstOrDefault(u => u.User.Id == userId);
            if (match is null) return Task.FromResult<AppUser?>(null);

            match.User.FullName = fullName.Trim();
            return Task.FromResult<AppUser?>(CloneUser(match.User));
        }
    }

    private static AppUser CloneUser(AppUser source) => new()
    {
        Id = source.Id,
        Email = source.Email,
        FullName = source.FullName,
        CreatedAt = source.CreatedAt
    };

    private static string HashPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 50_000, HashAlgorithmName.SHA256, 32);
        return $"{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string password, string storedHash)
    {
        var parts = storedHash.Split('.');
        if (parts.Length != 2) return false;

        var salt = Convert.FromBase64String(parts[0]);
        var expectedHash = Convert.FromBase64String(parts[1]);
        var actualHash = Rfc2898DeriveBytes.Pbkdf2(password, salt, 50_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
    }

    private sealed record UserRecord(AppUser User, string PasswordHash);
}
