using System.Text.RegularExpressions;
using Momentum.Models;

namespace Momentum.Services;

public sealed partial class FocusAudioService
{
    public sealed record SpotifyPreset(
        string Id,
        string Title,
        string Subtitle,
        EnergyLevel EnergyLevel,
        string EmbedUrl);

    public static readonly IReadOnlyList<SpotifyPreset> BuiltInPresets =
    [
        new("deep-focus", "Deep Focus", "Instrumental ambient for deep work", EnergyLevel.High,
            "https://open.spotify.com/embed/playlist/37i9dQZF1DWZeKCadgRdKQ?utm_source=generator&theme=0"),
        new("lofi-beats", "Lo-Fi Beats", "Steady chill beats for steady progress", EnergyLevel.Medium,
            "https://open.spotify.com/embed/playlist/37i9dQZF1DWWQRwui0ExPn?utm_source=generator&theme=0"),
        new("brain-food", "Brain Food", "Hypnotic electronics for light flow", EnergyLevel.Low,
            "https://open.spotify.com/embed/playlist/37i9dQZF1DWXLeA8Omikj7?utm_source=generator&theme=0"),
        new("peaceful-piano", "Peaceful Piano", "Calm acoustic piano for low-energy focus", EnergyLevel.Low,
            "https://open.spotify.com/embed/playlist/37i9dQZF1DX4sWSpwq3LiO?utm_source=generator&theme=0")
    ];

    public string ActiveTitle { get; private set; } = string.Empty;
    public string ActiveEmbedUrl { get; private set; } = string.Empty;
    public bool IsPlayerOpen { get; private set; }
    public bool IsMinimized { get; private set; }
    public bool AutoMatchEnergy { get; set; } = true;

    public string AmbientMode { get; private set; } = "off";
    public int AmbientVolume { get; private set; } = 50;

    public event Action? OnChange;

    public void PlayPreset(SpotifyPreset preset)
    {
        ActiveTitle = preset.Title;
        ActiveEmbedUrl = preset.EmbedUrl;
        IsPlayerOpen = true;
        IsMinimized = false;
        NotifyChanged();
    }

    public void PlayCustom(string title, string embedUrl)
    {
        ActiveTitle = string.IsNullOrWhiteSpace(title) ? "Spotify Focus" : title.Trim();
        ActiveEmbedUrl = embedUrl;
        IsPlayerOpen = true;
        IsMinimized = false;
        NotifyChanged();
    }

    public void OpenDefaultOrMatch(EnergyLevel level)
    {
        if (IsPlayerOpen && !string.IsNullOrEmpty(ActiveEmbedUrl))
        {
            IsMinimized = false;
            NotifyChanged();
            return;
        }

        var match = BuiltInPresets.FirstOrDefault(p => p.EnergyLevel == level) ?? BuiltInPresets[1];
        PlayPreset(match);
    }

    public void OnTaskFocusStarted(EnergyLevel level)
    {
        if (!AutoMatchEnergy) return;

        var match = BuiltInPresets.FirstOrDefault(p => p.EnergyLevel == level) ?? BuiltInPresets[1];
        if (!string.Equals(ActiveEmbedUrl, match.EmbedUrl, StringComparison.Ordinal))
        {
            PlayPreset(match);
        }
    }

    public void ToggleMinimized()
    {
        IsMinimized = !IsMinimized;
        NotifyChanged();
    }

    public void ClosePlayer()
    {
        IsPlayerOpen = false;
        ActiveEmbedUrl = string.Empty;
        ActiveTitle = string.Empty;
        NotifyChanged();
    }

    public void SetAmbientState(string mode, int volume)
    {
        AmbientMode = string.IsNullOrWhiteSpace(mode) ? "off" : mode;
        AmbientVolume = Math.Clamp(volume, 10, 100);
        NotifyChanged();
    }

    public static bool TryBuildSpotifyEmbedUrl(string rawUrl, out string embedUrl)
    {
        embedUrl = string.Empty;
        if (string.IsNullOrWhiteSpace(rawUrl)) return false;

        var trimmed = rawUrl.Trim();

        var uriMatch = SpotifyUriRegex().Match(trimmed);
        if (uriMatch.Success)
        {
            var kind = uriMatch.Groups[1].Value.ToLowerInvariant();
            var id = uriMatch.Groups[2].Value;
            embedUrl = $"https://open.spotify.com/embed/{kind}/{id}?utm_source=generator&theme=0";
            return true;
        }

        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
            string.Equals(uri.Host, "open.spotify.com", StringComparison.OrdinalIgnoreCase))
        {
            var pathMatch = SpotifyPathRegex().Match(uri.AbsolutePath);
            if (pathMatch.Success)
            {
                var kind = pathMatch.Groups[1].Value.ToLowerInvariant();
                var id = pathMatch.Groups[2].Value;
                embedUrl = $"https://open.spotify.com/embed/{kind}/{id}?utm_source=generator&theme=0";
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex("^spotify:(playlist|album|track):([A-Za-z0-9]{10,40})$", RegexOptions.IgnoreCase)]
    private static partial Regex SpotifyUriRegex();

    [GeneratedRegex("^/(?:embed/)?(?:intl-[a-z-]+/)?(playlist|album|track)/([A-Za-z0-9]{10,40})/?$", RegexOptions.IgnoreCase)]
    private static partial Regex SpotifyPathRegex();

    private void NotifyChanged() => OnChange?.Invoke();
}
