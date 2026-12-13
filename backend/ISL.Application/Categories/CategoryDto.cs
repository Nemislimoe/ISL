namespace ISL.Application.Categories;

public record CategoryDto(int Id, string Name, List<CategoryDto> Children);