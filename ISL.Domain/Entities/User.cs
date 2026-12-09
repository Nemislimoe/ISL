using Microsoft.AspNetCore.Identity;

namespace ISL.Domain.Entities;

public class User : IdentityUser<Guid>
{
    public string FirstName { get; set; } = string.Empty;
    public string LastName { get; set; } = string.Empty;
    public string? City { get; set; }
    public string? AvatarUrl { get; set; }
    public string? About { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public bool ShowPhone { get; set; }
    public bool ShowLastSeen { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public DateTime? DeletedAt { get; set; }
}