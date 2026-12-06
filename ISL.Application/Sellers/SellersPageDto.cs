namespace ISL.Application.Sellers;

public record SellersPageDto(
    IReadOnlyList<SellerListItemDto> Items,
    int Total,
    int Page,
    int PageSize);