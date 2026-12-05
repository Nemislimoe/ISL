namespace ISL.Application.Listings;

public enum ListingError
{
    None,
    NotFound,
    NotEditable,
    TooManyImages,
    ImageTooLarge,
    UnsupportedImageFormat,
    CategoryNotFound,
    CategoryNotLeaf,
    ValidationFailed
}

public record ListingResult(ListingError Error, ListingDto? Listing, List<string>? Errors = null)
{
    public static ListingResult Fail(ListingError error, List<string>? errors = null) => new(error, null, errors);
    public static ListingResult Ok(ListingDto listing) => new(ListingError.None, listing);
}