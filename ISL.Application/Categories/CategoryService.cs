using ISL.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace ISL.Application.Categories;

public class CategoryService(IAppDbContext db) : ICategoryService
{
    public async Task<List<CategoryDto>> GetTreeAsync(CancellationToken cancellationToken = default)
    {
        var all = await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Id)
            .Select(c => new { c.Id, c.Name, c.ParentId })
            .ToListAsync(cancellationToken);

        var byParent = all.ToLookup(c => c.ParentId);

        List<CategoryDto> Build(int? parentId) =>
            byParent[parentId]
                .Select(c => new CategoryDto(c.Id, c.Name, Build(c.Id)))
                .ToList();

        return Build(null);
    }
}