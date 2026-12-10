namespace ISL.Application.Reviews;

public static class RatingRounding
{
    public static double? Round(double? rating) =>
        rating is null ? null : Math.Round(rating.Value, 1, MidpointRounding.AwayFromZero);
}