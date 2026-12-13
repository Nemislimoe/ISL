namespace ISL.Application.Reviews;

public record ReviewResult(ReviewError Error, ReviewDto? Review, string[]? Errors = null)
{
    public static ReviewResult Ok(ReviewDto review) => new(ReviewError.None, review);

    public static ReviewResult Fail(ReviewError error, params string[] errors) => new(error, null, errors);
}