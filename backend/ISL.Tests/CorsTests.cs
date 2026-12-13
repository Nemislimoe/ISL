using Shouldly;

namespace ISL.Tests;

public class CorsTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const string Allowed = "http://allowed.test";

    [Theory]
    [InlineData(Allowed, true)]
    [InlineData("http://evil.test", false)]
    public async Task Preflight_allows_only_configured_origin(string origin, bool allowed)
    {
        var client = factory
            .WithWebHostBuilder(b => b.UseSetting("Cors:AllowedOrigins:0", Allowed))
            .CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/me/listings");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "authorization,content-type");

        var response = await client.SendAsync(request);

        response.Headers.Contains("Access-Control-Allow-Origin").ShouldBe(allowed);
    }
}