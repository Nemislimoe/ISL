using System.ComponentModel.DataAnnotations;

namespace ISL.Application.Profile;

public record UpdateProfileRequest(
    [Required, StringLength(100)] string FirstName,
    [Required, StringLength(100)] string LastName,
    [StringLength(100)] string? City,
    [StringLength(1000)] string? About,
    bool ShowPhone,
    bool ShowLastSeen);