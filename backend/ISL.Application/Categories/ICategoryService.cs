namespace ISL.Application.Categories;

public interface ICategoryService
{
    Task<List<CategoryDto>> GetTreeAsync(CancellationToken cancellationToken = default);
}