using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class ChangePasswordTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private async Task<(HttpClient Client, string RefreshToken)> CreateUserAsync(string email, string phone)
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

        return (client, json.GetProperty("refreshToken").GetString()!);
    }

    private static object Body(string current, string next, string confirm) =>
        new { currentPassword = current, newPassword = next, confirmNewPassword = confirm };

    [Fact]
    public async Task ChangePassword_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/me/change-password",
            Body("Test1234", "Test5678", "Test5678"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task ChangePassword_WrongCurrent_ReturnsBadRequest()
    {
        var (client, _) = await CreateUserAsync("pwd1@example.com", "+380501140001");

        var response = await client.PostAsJsonAsync("/api/me/change-password",
            Body("Wrong1234", "Test5678", "Test5678"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_Mismatch_ReturnsBadRequest()
    {
        var (client, _) = await CreateUserAsync("pwd2@example.com", "+380501140002");

        var response = await client.PostAsJsonAsync("/api/me/change-password",
            Body("Test1234", "Test5678", "Test9999"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_SameAsCurrent_ReturnsBadRequest()
    {
        var (client, _) = await CreateUserAsync("pwd3@example.com", "+380501140003");

        var response = await client.PostAsJsonAsync("/api/me/change-password",
            Body("Test1234", "Test1234", "Test1234"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_WeakNewPassword_ReturnsBadRequest()
    {
        var (client, _) = await CreateUserAsync("pwd4@example.com", "+380501140004");

        var response = await client.PostAsJsonAsync("/api/me/change-password",
            Body("Test1234", "weak", "weak"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task ChangePassword_Valid_ChangesPasswordAndRevokesRefreshTokens()
    {
        var (client, refreshToken) = await CreateUserAsync("pwd5@example.com", "+380501140005");

        var response = await client.PostAsJsonAsync("/api/me/change-password",
            Body("Test1234", "Test5678", "Test5678"));
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var anonymous = factory.CreateClient();

        var oldLogin = await anonymous.PostAsJsonAsync("/api/auth/login",
            new { login = "pwd5@example.com", password = "Test1234", rememberMe = false });
        oldLogin.StatusCode.ShouldNotBe(HttpStatusCode.OK);

        var refresh = await anonymous.PostAsJsonAsync("/api/auth/refresh", new { refreshToken });
        refresh.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}