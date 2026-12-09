namespace ISL.Application.Cart;

public interface ICartService
{
    Task<List<CartItemDto>> GetMineAsync(Guid userId, CancellationToken ct = default);
    Task<CartError> AddAsync(Guid userId, Guid listingId, CancellationToken ct = default);
    Task RemoveAsync(Guid userId, Guid listingId, CancellationToken ct = default);
}