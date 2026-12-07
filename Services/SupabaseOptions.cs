using System.Text;
using System.Text.Json;

namespace Momentum.Services;

public sealed class SupabaseOptions
{
    public string Url { get; }
    public string AnonKey { get; }

    public bool HasPublicClientConfig =>
        !string.IsNullOrWhiteSpace(Url) && !string.IsNullOrWhiteSpace(AnonKey);

    public SupabaseOptions(IConfiguration configuration)
    {
        Url = (configuration["Supabase:Url"] ?? configuration["SUPABASE_URL"] ?? string.Empty).Trim();
        AnonKey = (configuration["Supabase:AnonKey"] ?? configuration["SUPABASE_ANON_KEY"] ?? string.Empty).Trim();
    }

    /// <summary>
    /// Ensures a configured Supabase client key is the public anon/publishable key, never a privileged service_role key.
    /// </summary>
    public void ValidatePublicAnonKey(ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(AnonKey))
        {
            return;
        }

        if (AnonKey.StartsWith("sb_secret_", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Security warning: Supabase:AnonKey looks like a secret key instead of a public anon/publishable key.");
            return;
        }

        var parts = AnonKey.Split('.');
        if (parts.Length != 3)
        {
            return;
        }

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            var padding = (4 - payload.Length % 4) % 4;
            if (padding > 0)
            {
                payload = payload.PadRight(payload.Length + padding, '=');
            }

            var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("role", out var roleProp))
            {
                var role = roleProp.GetString();
                if (string.Equals(role, "service_role", StringComparison.OrdinalIgnoreCase))
                {
                    logger.LogWarning("Security warning: Supabase:AnonKey holds a service_role JWT. Replace it with the public anon key.");
                }
                else
                {
                    logger.LogInformation("Supabase public {Role} key validated.", role ?? "anon");
                }
            }
        }
        catch
        {
            // Non-JWT publishable keys do not need base64 JSON inspection.
        }
    }
}
