namespace Momentum.Models;

public class SavedPlaylist
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string SpotifyEmbedUrl { get; set; } = string.Empty;
    public EnergyLevel EnergyLevel { get; set; } = EnergyLevel.Medium;
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
