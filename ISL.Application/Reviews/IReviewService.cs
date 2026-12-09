namespace ISL.Application.Reviews;

public interface IReviewService
{
    Task<ReviewResult> CreateAsync(Guid userId, Guid orderId, CreateReviewRequest request, CancellationToken ct);
}