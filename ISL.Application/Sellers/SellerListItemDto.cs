namespace ISL.Application.Sellers;

public record SellerListItemDto(
    Guid Id,
    string FirstName,
    string LastName,
    string? AvatarUrl,
    string? City,
    int ListingsCount,
    DateTime MemberSince);