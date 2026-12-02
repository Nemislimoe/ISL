using System.Net;

namespace ISL.Tests;

public class CategoriesTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    [Fact]
    public async Task GetCategories_ReturnsOk()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}