using ISL.Application.Addresses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/me/addresses")]
[Authorize]
[ProducesResponseType(StatusCodes.Status401Unauthorized)]
public class AddressesController : ControllerBase
{
    private readonly IDeliveryAddressService _addressService;

    public AddressesController(IDeliveryAddressService addressService)
    {
        _addressService = addressService;
    }

    [HttpGet]
    [ProducesResponseType<List<DeliveryAddressDto>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        return Ok(await _addressService.GetMineAsync(userId, ct));
    }

    [HttpPost]
    [ProducesResponseType<DeliveryAddressDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(SaveDeliveryAddressRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _addressService.CreateAsync(userId, request, ct);

        return ToActionResult(result, created: true);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<DeliveryAddressDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, SaveDeliveryAddressRequest request, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var result = await _addressService.UpdateAsync(userId, id, request, ct);

        return ToActionResult(result, created: false);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();

        var error = await _addressService.DeleteAsync(userId, id, ct);

        return error == AddressError.NotFound ? NotFound() : NoContent();
    }

    private IActionResult ToActionResult(AddressResult result, bool created)
    {
        return result.Error switch
        {
            AddressError.None => created
                ? StatusCode(StatusCodes.Status201Created, result.Address)
                : Ok(result.Address),
            AddressError.NotFound => NotFound(),
            AddressError.TooManyAddresses => BadRequest(new { errors = new[] { "Максимум 10 адрес." } }),
            _ => BadRequest(new { errors = result.Errors ?? new List<string>() })
        };
    }

    private bool TryGetUserId(out Guid userId)
    {
        var sub = User.FindFirst("sub")?.Value;
        return Guid.TryParse(sub, out userId);
    }
}