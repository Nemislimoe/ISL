using System.Text.RegularExpressions;
using ISL.Application.Abstractions;
using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Addresses;

public class DeliveryAddressService : IDeliveryAddressService
{
    private const int MaxAddresses = 10;

    private static readonly Regex PhoneRegex = new(@"^\+380\d{9}$", RegexOptions.Compiled);

    private readonly IAppDbContext _db;

    public DeliveryAddressService(IAppDbContext db)
    {
        _db = db;
    }

    public async Task<List<DeliveryAddressDto>> GetMineAsync(Guid userId, CancellationToken ct = default)
    {
        var addresses = await _db.DeliveryAddresses
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.IsPrimary)
            .ThenByDescending(a => a.CreatedAt)
            .ToListAsync(ct);

        return addresses.Select(ToDto).ToList();
    }

    public async Task<AddressResult> CreateAsync(Guid userId, SaveDeliveryAddressRequest request, CancellationToken ct = default)
    {
        var errors = Validate(request);
        if (errors.Count > 0)
            return AddressResult.Fail(AddressError.ValidationFailed, errors);

        var addresses = await _db.DeliveryAddresses
            .Where(a => a.UserId == userId)
            .ToListAsync(ct);

        if (addresses.Count >= MaxAddresses)
            return AddressResult.Fail(AddressError.TooManyAddresses);

        var isPrimary = request.IsPrimary || addresses.Count == 0;
        if (isPrimary)
        {
            foreach (var other in addresses)
                other.IsPrimary = false;
        }

        var now = DateTime.UtcNow;
        var address = new DeliveryAddress
        {
            UserId = userId,
            Name = request.Name.Trim(),
            Method = request.Method,
            City = request.City.Trim(),
            Details = request.Details.Trim(),
            RecipientName = request.RecipientName.Trim(),
            Phone = request.Phone.Trim(),
            IsPrimary = isPrimary,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.DeliveryAddresses.Add(address);
        await _db.SaveChangesAsync(ct);

        return AddressResult.Ok(ToDto(address));
    }

    public async Task<AddressResult> UpdateAsync(Guid userId, Guid id, SaveDeliveryAddressRequest request, CancellationToken ct = default)
    {
        var addresses = await _db.DeliveryAddresses
            .Where(a => a.UserId == userId)
            .ToListAsync(ct);

        var address = addresses.FirstOrDefault(a => a.Id == id);
        if (address is null)
            return AddressResult.Fail(AddressError.NotFound);

        var errors = Validate(request);
        if (errors.Count > 0)
            return AddressResult.Fail(AddressError.ValidationFailed, errors);

        if (request.IsPrimary && !address.IsPrimary)
        {
            foreach (var other in addresses)
                other.IsPrimary = false;

            address.IsPrimary = true;
        }

        address.Name = request.Name.Trim();
        address.Method = request.Method;
        address.City = request.City.Trim();
        address.Details = request.Details.Trim();
        address.RecipientName = request.RecipientName.Trim();
        address.Phone = request.Phone.Trim();
        address.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        return AddressResult.Ok(ToDto(address));
    }

    public async Task<AddressError> DeleteAsync(Guid userId, Guid id, CancellationToken ct = default)
    {
        var addresses = await _db.DeliveryAddresses
            .Where(a => a.UserId == userId)
            .ToListAsync(ct);

        var address = addresses.FirstOrDefault(a => a.Id == id);
        if (address is null)
            return AddressError.NotFound;

        _db.DeliveryAddresses.Remove(address);

        if (address.IsPrimary)
        {
            var newest = addresses
                .Where(a => a.Id != id)
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefault();

            if (newest is not null)
                newest.IsPrimary = true;
        }

        await _db.SaveChangesAsync(ct);

        return AddressError.None;
    }

    private static List<string> Validate(SaveDeliveryAddressRequest request)
    {
        var errors = new List<string>();

        var name = request.Name?.Trim() ?? "";
        if (name.Length == 0 || name.Length > 50)
            errors.Add("Назва адреси обов'язкова, до 50 символів.");

        if (request.Method is not (DeliveryMethod.Branch or DeliveryMethod.Courier))
            errors.Add("Спосіб доставки має бути «Відділення» або «Кур'єр».");

        var city = request.City?.Trim() ?? "";
        if (city.Length == 0 || city.Length > 100)
            errors.Add("Місто обов'язкове, до 100 символів.");

        var details = request.Details?.Trim() ?? "";
        if (details.Length == 0 || details.Length > 200)
            errors.Add("Відділення або вулиця обов'язкові, до 200 символів.");

        var recipient = request.RecipientName?.Trim() ?? "";
        if (recipient.Length == 0 || recipient.Length > 100)
            errors.Add("Ім'я отримувача обов'язкове, до 100 символів.");

        if (!PhoneRegex.IsMatch(request.Phone?.Trim() ?? ""))
            errors.Add("Телефон має бути у форматі +380XXXXXXXXX.");

        return errors;
    }

    private static DeliveryAddressDto ToDto(DeliveryAddress a) =>
        new(a.Id, a.Name, a.Method, a.City, a.Details, a.RecipientName, a.Phone, a.IsPrimary);
}