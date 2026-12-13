namespace ISL.Application.Reviews;

public record SellerReviewDto(
    Guid Id,
    string AuthorName,
    int Rating,
    string? Comment,
    DateTime CreatedAt,
    List<string> Items);