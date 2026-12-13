using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class AvatarTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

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

    private static MultipartFormDataContent FileContent(byte[] bytes, string fileName, string contentType)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        var form = new MultipartFormDataContent();
        form.Add(file, "file", fileName);
        return form;
    }

    [Fact]
    public async Task UploadAvatar_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync("/api/me/avatar", FileContent(Png, "a.png", "image/png"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task UploadAvatar_NotAnImage_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("avatar1@example.com", "+380501130001");
        var fake = Encoding.UTF8.GetBytes("це не зображення");

        var response = await client.PostAsync("/api/me/avatar", FileContent(fake, "a.png", "image/png"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task UploadAvatar_ValidPng_SavesAndServesFile()
    {
        var client = await CreateAuthorizedClientAsync("avatar2@example.com", "+380501130002");

        var response = await client.PostAsync("/api/me/avatar", FileContent(Png, "a.png", "image/png"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var url = json.GetProperty("avatarUrl").GetString();
        url.ShouldNotBeNull();
        url.ShouldStartWith("/uploads/avatars/");

        var file = await client.GetAsync(url);
        file.StatusCode.ShouldBe(HttpStatusCode.OK);
    }
    
    [Fact]
    public async Task UploadAvatar_TooLarge_ReturnsPayloadTooLarge()
    {
        var client = await CreateAuthorizedClientAsync("avatar3@example.com", "+380501130003");
        var big = new byte[5 * 1024 * 1024 + 1];
        Png.CopyTo(big, 0);

        var response = await client.PostAsync("/api/me/avatar", FileContent(big, "a.png", "image/png"));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task UploadAvatar_Replace_DeletesOldFile()
    {
        var client = await CreateAuthorizedClientAsync("avatar4@example.com", "+380501130004");

        var first = await client.PostAsync("/api/me/avatar", FileContent(Png, "a.png", "image/png"));
        var firstUrl = (await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avatarUrl").GetString()!;

        var second = await client.PostAsync("/api/me/avatar", FileContent(Png, "b.png", "image/png"));
        var secondUrl = (await second.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avatarUrl").GetString()!;

        secondUrl.ShouldNotBe(firstUrl);
        (await client.GetAsync(firstUrl)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await client.GetAsync(secondUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteAvatar_RemovesFileAndClearsUrl()
    {
        var client = await CreateAuthorizedClientAsync("avatar5@example.com", "+380501130005");

        var upload = await client.PostAsync("/api/me/avatar", FileContent(Png, "a.png", "image/png"));
        var url = (await upload.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("avatarUrl").GetString()!;

        var delete = await client.DeleteAsync("/api/me/avatar");

        delete.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await delete.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("avatarUrl").ValueKind.ShouldBe(JsonValueKind.Null);
        (await client.GetAsync(url)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}