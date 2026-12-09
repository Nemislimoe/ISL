namespace ISL.Application.Orders;

public interface IOrderService
{
    Task<CheckoutResult> CheckoutAsync(Guid buyerId, CheckoutRequest request, CancellationToken ct = default);
    Task<OrderResult> PayAsync(Guid buyerId, Guid orderId, CancellationToken ct = default);
    Task<OrdersPageDto> GetMineListAsync(Guid buyerId, OrderTab tab, string? search, int page, int pageSize, CancellationToken ct = default);
    Task<OrderDto?> GetMineAsync(Guid buyerId, Guid orderId, CancellationToken ct = default);
    Task<OrderResult> CancelAsync(Guid buyerId, Guid orderId, CancelOrderRequest request, CancellationToken ct = default);
    Task<OrderResult> ConfirmAsync(Guid buyerId, Guid orderId, CancellationToken ct = default);
}