namespace ISL.Application.Reviews;

public record ReviewDto(Guid Id, int Rating, string? Comment, DateTime CreatedAt);