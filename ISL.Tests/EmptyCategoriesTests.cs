using System.Net;
using Shouldly;

namespace ISL.Tests;

public class EmptyCategoriesTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    [Fact]
    public async Task GetCategories_WhenNoCategories_ReturnsOkWithEmptyList()
    {
        await factory.DeleteAllCategoriesAsync();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/categories");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldBe("[]");
    }
}