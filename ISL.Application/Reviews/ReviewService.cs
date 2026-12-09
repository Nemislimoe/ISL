using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using ISL.Application.Abstractions;

namespace ISL.Application.Reviews;

public class ReviewService : IReviewService
{
    private const int MaxCommentLength = 1000;

    private readonly IAppDbContext _db;

    public ReviewService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<ReviewResult> CreateAsync(
        Guid userId, Guid orderId, CreateReviewRequest request, CancellationToken ct)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orderId && o.BuyerId == userId, ct);

        if (order is null)
            return ReviewResult.Fail(ReviewError.NotFound, "Замовлення не знайдено.");

        var comment = string.IsNullOrWhiteSpace(request.Comment) ? null : request.Comment.Trim();

        if (request.Rating is < 1 or > 5)
            return ReviewResult.Fail(ReviewError.ValidationFailed, "Оцінка має бути від 1 до 5.");

        if (comment?.Length > MaxCommentLength)
            return ReviewResult.Fail(ReviewError.ValidationFailed,
                $"Текст відгуку не може перевищувати {MaxCommentLength} символів.");

        if (order.Status != OrderStatus.Delivered)
            return ReviewResult.Fail(ReviewError.Conflict,
                "Відгук можна залишити лише після отримання замовлення.");

        if (await _db.Users.AnyAsync(u => u.Id == order.SellerId && u.DeletedAt != null, ct))
            return ReviewResult.Fail(ReviewError.Conflict, "Акаунт продавця видалено.");

        if (await _db.Reviews.AnyAsync(r => r.OrderId == orderId, ct))
            return ReviewResult.Fail(ReviewError.Conflict, "Відгук на це замовлення вже залишено.");

        var review = new Review
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            AuthorId = userId,
            SellerId = order.SellerId,
            Rating = request.Rating,
            Comment = comment,
            CreatedAt = DateTime.UtcNow
        };

        _db.Reviews.Add(review);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // одночасний повторний запит: спрацював унікальний індекс на OrderId
            return ReviewResult.Fail(ReviewError.Conflict, "Відгук на це замовлення вже залишено.");
        }

        return ReviewResult.Ok(new ReviewDto(review.Id, review.Rating, review.Comment, review.CreatedAt));
    }
}