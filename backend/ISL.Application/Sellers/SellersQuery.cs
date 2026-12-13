namespace ISL.Application.Sellers;

public record SellersQuery(
    string? Search = null,
    SellerSort Sort = SellerSort.New,
    int Page = 1,
    int PageSize = 24);