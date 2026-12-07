namespace ISL.Application.Addresses;

public enum AddressError
{
    None,
    NotFound,
    TooManyAddresses,
    ValidationFailed
}

public record AddressResult(AddressError Error, DeliveryAddressDto? Address, List<string>? Errors = null)
{
    public static AddressResult Fail(AddressError error, List<string>? errors = null) => new(error, null, errors);
    public static AddressResult Ok(DeliveryAddressDto address) => new(AddressError.None, address);
}