using System.Net;
using System.Net.Http.Json;
using Shouldly;

namespace ISL.Tests;

public class AuthTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private static object NewUser(string email, string phone) => new
    {
        firstName = "Тест",
        lastName = "Тестовий",
        email,
        phone,
        password = "Test1234",
        confirmPassword = "Test1234",
        acceptTerms = true
    };

    [Fact]
    public async Task Register_WithValidData_ReturnsOk()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("reg1@example.com", "+380501110001"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Register_WithDuplicatePhone_ReturnsBadRequest()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("dup1@example.com", "+380501110002"));

        var response = await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("dup2@example.com", "+380501110002"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
    
    [Fact]
    public async Task Login_WithUnconfirmedEmail_ReturnsBadRequest()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("login1@example.com", "+380501110003"));

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            login = "login1@example.com",
            password = "Test1234",
            rememberMe = false
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsBadRequest()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("login2@example.com", "+380501110004"));

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            login = "login2@example.com",
            password = "Wrong1234",
            rememberMe = false
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
    
    [Fact]
    public async Task Login_AfterFiveWrongPasswords_IsLockedOut()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("lock1@example.com", "+380501110005"));

        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync("/api/auth/login", new
            {
                login = "lock1@example.com",
                password = "Wrong1234",
                rememberMe = false
            });
        }

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            login = "lock1@example.com",
            password = "Test1234",
            rememberMe = false
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("Забагато невдалих спроб");
    }
    
    [Fact]
    public async Task FullFlow_Register_Confirm_Login_ReturnsTokens()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("flow1@example.com", "+380501110006"));

        var code = factory.Emails.GetLastCode("flow1@example.com");
        code.ShouldNotBeNull();

        var confirm = await client.PostAsJsonAsync("/api/auth/confirm-email", new
        {
            email = "flow1@example.com",
            code
        });
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);

        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            login = "flow1@example.com",
            password = "Test1234",
            rememberMe = false
        });
        login.StatusCode.ShouldBe(HttpStatusCode.OK);

        var body = await login.Content.ReadAsStringAsync();
        body.ShouldContain("accessToken");
        body.ShouldContain("refreshToken");
    }
    
    [Fact]
    public async Task ConfirmEmail_WithExpiredCode_ReturnsBadRequest()
    {
        var client = factory.CreateClient();
        await client.PostAsJsonAsync(
            "/api/auth/register", NewUser("expired1@example.com", "+380501110007"));
        var code = factory.Emails.GetLastCode("expired1@example.com");
        code.ShouldNotBeNull();

        await factory.ExpireVerificationCodesAsync("expired1@example.com");

        var response = await client.PostAsJsonAsync("/api/auth/confirm-email", new
        {
            email = "expired1@example.com",
            code
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await response.Content.ReadAsStringAsync();
        body.ShouldContain("прострочений");
    }
}