namespace ISL.Application.Sales;

public enum SaleError
{
    NotFound,
    ValidationFailed,
    Conflict
}

public record SaleResult(SaleError? Error, SaleDto? Sale, string? Message)
{
    public static SaleResult Fail(SaleError error, string message) => new(error, null, message);
    public static SaleResult Ok(SaleDto sale) => new(null, sale, null);
}