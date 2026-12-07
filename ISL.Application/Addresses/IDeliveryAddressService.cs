namespace ISL.Application.Addresses;

public interface IDeliveryAddressService
{
    Task<List<DeliveryAddressDto>> GetMineAsync(Guid userId, CancellationToken ct = default);

    Task<AddressResult> CreateAsync(Guid userId, SaveDeliveryAddressRequest request, CancellationToken ct = default);

    Task<AddressResult> UpdateAsync(Guid userId, Guid addressId, SaveDeliveryAddressRequest request, CancellationToken ct = default);

    Task<AddressError> DeleteAsync(Guid userId, Guid addressId, CancellationToken ct = default);
}