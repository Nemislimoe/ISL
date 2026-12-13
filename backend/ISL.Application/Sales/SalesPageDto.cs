using ISL.Application.Orders;

namespace ISL.Application.Sales;

public record SalesPageDto(
    List<SaleListItemDto> Items,
    int Total,
    int Page,
    int PageSize,
    OrderCountsDto Counts);