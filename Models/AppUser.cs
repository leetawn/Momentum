namespace Momentum.Models;

public class AppUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public string FirstName
    {
        get
        {
            if (string.IsNullOrWhiteSpace(FullName)) return Email.Split('@')[0];
            return FullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        }
    }

    public string Initials
    {
        get
        {
            var source = string.IsNullOrWhiteSpace(FullName) ? Email : FullName;
            var parts = source.Trim().Split([' ', '.', '_', '@'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "M";
            if (parts.Length == 1) return parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
            return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}";
        }
    }
}
