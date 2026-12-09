namespace ISL.Application.Orders;

public record CheckoutResult(OrderError Error, List<OrderDto>? Orders, List<string>? Errors = null)
{
    public static CheckoutResult Fail(OrderError error, List<string>? errors = null) => new(error, null, errors);
    public static CheckoutResult Ok(List<OrderDto> orders) => new(OrderError.None, orders);
}