using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class PasswordResetTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const string OldPassword = "Test1234";
    private const string NewPassword = "Newpass123";

    private static int _counter;

    private async Task<(HttpClient Client, string Email)> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        var email = $"reset{n}@example.com";
        var client = factory.CreateClient();

        var register = await client.PostAsJsonAsync("/api/auth/register", new
        {
            firstName = "Тест",
            lastName = "Тестовий",
            email,
            phone = $"+380501300{n:000}",
            password = OldPassword,
            confirmPassword = OldPassword,
            acceptTerms = true
        });
        register.StatusCode.ShouldBe(HttpStatusCode.OK);

        var confirm = await client.PostAsJsonAsync("/api/auth/confirm-email",
            new { email, code = factory.Emails.GetLastCode(email) });
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (client, email);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync("/api/auth/login", new { login = email, password, rememberMe = false });

    private static Task<HttpResponseMessage> ResetAsync(HttpClient client, string email, string code,
        string password = NewPassword, string? confirm = null) =>
        client.PostAsJsonAsync("/api/auth/reset-password",
            new { email, code, newPassword = password, confirmNewPassword = confirm ?? password });

    private async Task<string> RequestCodeAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync("/api/auth/forgot-password", new { email });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return factory.Emails.GetLastCode(email)!;
    }

    [Fact]
    public async Task Reset_ChangesPassword_AndEndsSessions()
    {
        var (client, email) = await NewUserAsync();
        var login = await LoginAsync(client, email, OldPassword);
        var tokens = await login.Content.ReadFromJsonAsync<JsonElement>();
        var refreshToken = tokens.GetProperty("refreshToken").GetString();

        var code = await RequestCodeAsync(client, email);
        (await ResetAsync(client, email, code)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await LoginAsync(client, email, OldPassword)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await LoginAsync(client, email, NewPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.PostAsJsonAsync("/api/auth/refresh", new { refreshToken }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // код одноразовий
        (await ResetAsync(client, email, code)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UnknownEmail_GetsSameAnswer_AndNoCode()
    {
        var client = factory.CreateClient();
        const string email = "nobody@example.com";

        var code = await RequestCodeAsync(client, email);

        code.ShouldBeNull();
        (await ResetAsync(client, email, "123456")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task FiveWrongCodes_BlockEvenTheRightOne()
    {
        var (client, email) = await NewUserAsync();
        var code = await RequestCodeAsync(client, email);
        var wrong = code == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++)
            (await ResetAsync(client, email, wrong)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await ResetAsync(client, email, code)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task BadNewPassword_IsRejected_AndCodeStillWorks()
    {
        var (client, email) = await NewUserAsync();
        var code = await RequestCodeAsync(client, email);

        (await ResetAsync(client, email, code, "weak")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ResetAsync(client, email, code, NewPassword, "Other1234"))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await ResetAsync(client, email, code)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}