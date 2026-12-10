namespace ISL.Application.Reviews;

public interface IReviewService
{
    Task<ReviewResult> CreateAsync(Guid userId, Guid orderId, CreateReviewRequest request, CancellationToken ct);
    Task<SellerReviewsPageDto?> GetBySellerAsync(Guid sellerId, int page, int pageSize, CancellationToken ct);
}