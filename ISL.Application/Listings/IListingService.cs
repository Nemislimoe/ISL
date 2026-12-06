namespace ISL.Application.Listings;

public interface IListingService
{
    Task<ListingResult> CreateDraftAsync(Guid sellerId, SaveListingRequest request, CancellationToken ct = default);

    Task<ListingResult> UpdateAsync(Guid sellerId, Guid listingId, SaveListingRequest request, CancellationToken ct = default);

    Task<ListingResult> PublishAsync(Guid sellerId, Guid listingId, CancellationToken ct = default);

    Task<ListingResult> DeactivateAsync(Guid sellerId, Guid listingId, CancellationToken ct = default);

    Task<ListingResult> ActivateAsync(Guid sellerId, Guid listingId, CancellationToken ct = default);

    Task<ListingResult> AddImageAsync(Guid sellerId, Guid listingId, Stream content, long length, CancellationToken ct = default);

    Task<ListingResult> DeleteImageAsync(Guid sellerId, Guid listingId, Guid imageId, CancellationToken ct = default);

    Task<ListingDto?> GetMineAsync(Guid sellerId, Guid listingId, CancellationToken ct = default);

    Task<MyListingsPageDto> GetMineListAsync(Guid sellerId, ListingTab tab, string? search, int page, int pageSize, CancellationToken ct = default);
    
    Task<string?> GetPhoneAsync(Guid listingId, CancellationToken ct = default);
}