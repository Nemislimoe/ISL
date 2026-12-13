namespace ISL.Application.Orders;

public record OrderResult(OrderError Error, OrderDto? Order, List<string>? Errors = null)
{
    public static OrderResult Fail(OrderError error, List<string>? errors = null) => new(error, null, errors);
    public static OrderResult Ok(OrderDto order) => new(OrderError.None, order);
}