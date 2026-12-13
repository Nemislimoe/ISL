using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace ISL.Tests;

public class RateLimitTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    [Fact]
    public async Task Auth_requests_over_limit_get_429()
    {
        var client = factory
            .WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RateLimiting:AuthPermitLimit"] = "2"
                })))
            .CreateClient();
        var body = new { login = "nobody@example.com", password = "Test1234", rememberMe = false };

        for (var i = 0; i < 2; i++)
            (await client.PostAsJsonAsync("/api/auth/login", body))
                .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var rejected = await client.PostAsJsonAsync("/api/auth/login", body);

        rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }
}