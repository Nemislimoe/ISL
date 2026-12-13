using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class ProblemDetailsTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    [Theory]
    [InlineData("/api/me", HttpStatusCode.Unauthorized)]
    [InlineData("/api/no-such-route", HttpStatusCode.NotFound)]
    public async Task Empty_error_response_has_errors_array(string url, HttpStatusCode status)
    {
        var response = await factory.CreateClient().GetAsync(url);

        await ShouldBeProblemAsync(response, status);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"login":"nobody@example.com","password":"Test1234","rememberMe":false}""")]
    public async Task Bad_request_has_error_messages(string body)
    {
        var content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await factory.CreateClient().PostAsync("/api/auth/login", content);

        var errors = await ShouldBeProblemAsync(response, HttpStatusCode.BadRequest);
        errors.GetArrayLength().ShouldBeGreaterThan(0);
    }

    private static async Task<JsonElement> ShouldBeProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        response.StatusCode.ShouldBe(status);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var errors = json.GetProperty("errors");
        errors.ValueKind.ShouldBe(JsonValueKind.Array);
        return errors;
    }
}