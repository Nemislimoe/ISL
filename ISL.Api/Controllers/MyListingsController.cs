using ISL.Application.Listings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me/listings")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class MyListingsController : ControllerBase
{
    private const long MaxImageBytes = 10 * 1024 * 1024;

    private readonly IListingService _listingService;

    public MyListingsController(IListingService listingService)
    {
        _listingService = listingService;
    }

    [HttpGet]
    [ProducesResponseType<MyListingsPageDto>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        [FromQuery] ListingTab tab = ListingTab.Active,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.GetMineListAsync(userId, tab, search, page, pageSize, ct);

        return Ok(result);
    }

    [HttpPost]
    [ProducesResponseType<ListingDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(SaveListingRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.CreateDraftAsync(userId, request, ct);

        return result.Error switch
        {
            ListingError.None => CreatedAtAction(nameof(Get), new { id = result.Listing!.Id }, result.Listing),
            ListingError.CategoryNotFound => BadRequest(new { errors = new[] { "Категорію не знайдено." } }),
            ListingError.CategoryNotLeaf => BadRequest(new { errors = new[] { "Оберіть підкатегорію." } }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var listing = await _listingService.GetMineAsync(userId, id, ct);

        return listing is null ? NotFound() : Ok(listing);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(Guid id, SaveListingRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.UpdateAsync(userId, id, request, ct);

        return result.Error switch
        {
            ListingError.None => Ok(result.Listing),
            ListingError.NotFound => NotFound(),
            ListingError.NotEditable => Conflict(new { errors = new[] { "Це оголошення не можна редагувати." } }),
            ListingError.CategoryNotFound => BadRequest(new { errors = new[] { "Категорію не знайдено." } }),
            ListingError.CategoryNotLeaf => BadRequest(new { errors = new[] { "Оберіть підкатегорію." } }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }

    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.PublishAsync(userId, id, ct);

        return result.Error switch
        {
            ListingError.None => Ok(result.Listing),
            ListingError.NotFound => NotFound(),
            ListingError.NotEditable => Conflict(new { errors = new[] { "Опублікувати можна лише чернетку." } }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }

    [HttpPost("{id:guid}/deactivate")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Deactivate(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.DeactivateAsync(userId, id, ct);

        return result.Error switch
        {
            ListingError.None => Ok(result.Listing),
            ListingError.NotFound => NotFound(),
            _ => Conflict(new { errors = new[] { "Деактивувати можна лише активне оголошення." } })
        };
    }

    [HttpPost("{id:guid}/activate")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Activate(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.ActivateAsync(userId, id, ct);

        return result.Error switch
        {
            ListingError.None => Ok(result.Listing),
            ListingError.NotFound => NotFound(),
            ListingError.NotEditable => Conflict(new { errors = new[] { "Активувати можна лише деактивоване оголошення." } }),
            _ => BadRequest(new { errors = result.Errors })
        };
    }

    [HttpPost("{id:guid}/images")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [RequestSizeLimit(MaxImageBytes + 1024 * 1024)]
    public async Task<IActionResult> AddImage(Guid id, IFormFile? file, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        if (file is null || file.Length == 0)
            return BadRequest(new { errors = new[] { "Файл не передано." } });

        await using var stream = file.OpenReadStream();
        var result = await _listingService.AddImageAsync(userId, id, stream, file.Length, ct);

        return result.Error switch
        {
            ListingError.None => Ok(result.Listing),
            ListingError.NotFound => NotFound(),
            ListingError.NotEditable => Conflict(new { errors = new[] { "Це оголошення не можна редагувати." } }),
            ListingError.TooManyImages => BadRequest(new { errors = new[] { "Максимум 10 фото." } }),
            ListingError.ImageTooLarge => StatusCode(StatusCodes.Status413PayloadTooLarge,
                new { errors = new[] { "Файл завеликий. Максимум 10 МБ." } }),
            _ => BadRequest(new { errors = new[] { "Непідтримуваний формат. Дозволені JPEG, PNG, WebP." } })
        };
    }

    [HttpDelete("{id:guid}/images/{imageId:guid}")]
    [ProducesResponseType<ListingDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteImage(Guid id, Guid imageId, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _listingService.DeleteImageAsync(userId, id, imageId, ct);

        return result.Error switch
        {
            ListingError.None => Ok(result.Listing),
            ListingError.NotFound => NotFound(),
            ListingError.ValidationFailed => BadRequest(new { errors = result.Errors }),
            _ => Conflict(new { errors = new[] { "Це оголошення не можна редагувати." } })
        };
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}