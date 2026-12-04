using Momentum.Models;

namespace Momentum.Services;

/// <summary>
/// Authentication abstraction for Momentum.
/// Currently backed by <see cref="InMemoryAuthService"/>; replace with
/// a SupabaseAuthService implementation when connecting Supabase Auth.
/// </summary>
public interface IAuthService
{
    bool IsSupabaseConfigured { get; }

    Task<(bool Succeeded, string? Error, AppUser? User)> AuthenticateAsync(string email, string password);
    Task<(bool Succeeded, string? Error, AppUser? User)> RegisterAsync(string fullName, string email, string password);
    Task<AppUser> GetDemoUserAsync();
    Task<AppUser?> GetUserByIdAsync(Guid userId);
    Task<AppUser?> UpdateProfileAsync(Guid userId, string fullName);
}
