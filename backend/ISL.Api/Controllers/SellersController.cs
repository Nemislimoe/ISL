using ISL.Application.Sellers;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/sellers")]
public class SellersController : ControllerBase
{
    private readonly ISellerService _sellerService;

    public SellersController(ISellerService sellerService)
    {
        _sellerService = sellerService;
    }

    [HttpGet]
    public async Task<ActionResult<SellersPageDto>> Search([FromQuery] SellersQuery query, CancellationToken ct)
    {
        return Ok(await _sellerService.SearchAsync(query, ct));
    }
}