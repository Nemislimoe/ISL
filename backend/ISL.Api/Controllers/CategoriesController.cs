using ISL.Application.Categories;
using Microsoft.AspNetCore.Mvc;

namespace ISL.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class CategoriesController(ICategoryService categoryService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<CategoryDto>>> GetTree(CancellationToken ct)
    {
        var tree = await categoryService.GetTreeAsync(ct);

        return Ok(tree);
    }
}