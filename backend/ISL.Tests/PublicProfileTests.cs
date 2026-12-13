using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class PublicProfileTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private async Task<HttpClient> CreateAuthorizedClientAsync(string email, string phone)
    {
        var client = factory.CreateClient();

        await client.PostAsJsonAsync("/api/auth/register", new
        {
            firstName = "Тест",
            lastName = "Тестовий",
            email,
            phone,
            password = "Test1234",
            confirmPassword = "Test1234",
            acceptTerms = true
        });

        var code = factory.Emails.GetLastCode(email);
        code.ShouldNotBeNull();

        await client.PostAsJsonAsync("/api/auth/confirm-email", new { email, code });

        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            login = email,
            password = "Test1234",
            rememberMe = false
        });
        login.StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await login.Content.ReadFromJsonAsync<JsonElement>();
        var token = json.GetProperty("accessToken").GetString();
        token.ShouldNotBeNull();

        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    [Fact]
    public async Task GetPublic_WithoutToken_ReturnsOnlyPublicFields()
    {
        var client = await CreateAuthorizedClientAsync("public1@example.com", "+380501150001");

        var me = await client.GetFromJsonAsync<JsonElement>("/api/me");
        var id = me.GetProperty("id").GetGuid();

        var anonymous = factory.CreateClient();
        var response = await anonymous.GetAsync($"/api/users/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("id").GetGuid().ShouldBe(id);
        json.GetProperty("firstName").GetString().ShouldBe("Тест");
        json.TryGetProperty("email", out _).ShouldBeFalse();
        json.TryGetProperty("phone", out _).ShouldBeFalse();
        json.TryGetProperty("showPhone", out _).ShouldBeFalse();
        json.TryGetProperty("showLastSeen", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task GetPublic_UnknownId_ReturnsNotFound()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/users/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}