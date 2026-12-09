namespace ISL.Application.Orders;

public record OrdersPageDto(
    List<OrderListItemDto> Items,
    int Total,
    int Page,
    int PageSize,
    OrderCountsDto Counts);