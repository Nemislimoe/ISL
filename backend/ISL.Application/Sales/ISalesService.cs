using ISL.Application.Orders;

namespace ISL.Application.Sales;

public interface ISalesService
{
    Task<SalesPageDto> GetListAsync(Guid sellerId, OrderTab tab, string? search, int page, int pageSize, CancellationToken ct = default);
    Task<SaleDto?> GetAsync(Guid sellerId, Guid orderId, CancellationToken ct = default);
    Task<SalesStatsDto> GetStatsAsync(Guid sellerId, CancellationToken ct = default);
    Task<SaleResult> ShipAsync(Guid sellerId, Guid orderId, string? trackingNumber, CancellationToken ct = default);
    Task<SaleResult> MarkInTransitAsync(Guid sellerId, Guid orderId, CancellationToken ct = default);
}