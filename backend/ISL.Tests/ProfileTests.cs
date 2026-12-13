using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class ProfileTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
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
    public async Task GetMe_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/me");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetMe_WithToken_ReturnsProfile()
    {
        var client = await CreateAuthorizedClientAsync("profile1@example.com", "+380501120001");

        var response = await client.GetAsync("/api/me");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("email").GetString().ShouldBe("profile1@example.com");
        json.GetProperty("firstName").GetString().ShouldBe("Тест");
    }

    [Fact]
    public async Task UpdateMe_WithValidData_SavesChanges()
    {
        var client = await CreateAuthorizedClientAsync("profile2@example.com", "+380501120002");

        var put = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "  Олена ",
            lastName = "Коваль",
            city = "Кривий Ріг",
            about = "Продаю дитячі речі.",
            showPhone = true,
            showLastSeen = false
        });
        put.StatusCode.ShouldBe(HttpStatusCode.OK);

        var get = await client.GetAsync("/api/me");
        var json = await get.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("firstName").GetString().ShouldBe("Олена");
        json.GetProperty("city").GetString().ShouldBe("Кривий Ріг");
        json.GetProperty("showPhone").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task UpdateMe_WithEmptyFirstName_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("profile3@example.com", "+380501120003");

        var response = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "",
            lastName = "Коваль",
            city = "Кривий Ріг",
            about = "test",
            showPhone = true,
            showLastSeen = false
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}