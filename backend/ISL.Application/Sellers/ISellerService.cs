namespace ISL.Application.Sellers;

public interface ISellerService
{
    Task<SellersPageDto> SearchAsync(SellersQuery query, CancellationToken ct = default);
}