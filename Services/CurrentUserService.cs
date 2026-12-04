using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Momentum.Models;

namespace Momentum.Services;

public class CurrentUserService
{
    private readonly AuthenticationStateProvider _authStateProvider;
    private readonly IAuthService _authService;

    public Guid? CachedUserId { get; private set; }

    public CurrentUserService(AuthenticationStateProvider authStateProvider, IAuthService authService)
    {
        _authStateProvider = authStateProvider;
        _authService = authService;
    }

    public async Task<Guid?> GetUserIdAsync()
    {
        var state = await _authStateProvider.GetAuthenticationStateAsync();
        var rawId = state.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (Guid.TryParse(rawId, out var parsed))
        {
            CachedUserId = parsed;
            return parsed;
        }

        CachedUserId = null;
        return null;
    }

    public async Task<AppUser?> GetCurrentUserAsync()
    {
        var state = await _authStateProvider.GetAuthenticationStateAsync();
        if (state.User.Identity?.IsAuthenticated != true) return null;

        var rawId = state.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(rawId, out var userId)) return null;

        CachedUserId = userId;
        var profile = await _authService.GetUserByIdAsync(userId);
        if (profile is not null) return profile;

        return new AppUser
        {
            Id = userId,
            Email = state.User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
            FullName = state.User.FindFirstValue(ClaimTypes.Name) ?? "Momentum User"
        };
    }
}
