using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class AddressTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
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

    private static object Body(string name = "Дім", string method = "Branch", string details = "Відділення №5",
        string phone = "+380501200099", bool isPrimary = false) => new
    {
        name,
        method,
        city = "Кривий Ріг",
        details,
        recipientName = "Олена Коваль",
        phone,
        isPrimary
    };

    private static async Task<JsonElement> CreateAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/me/addresses", body);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/me/addresses");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
    }

    [Fact]
    public async Task Addresses_WithoutToken_ReturnUnauthorized()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();

        (await client.GetAsync("/api/me/addresses")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PostAsJsonAsync("/api/me/addresses", Body())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PutAsJsonAsync($"/api/me/addresses/{id}", Body())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.DeleteAsync($"/api/me/addresses/{id}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_First_BecomesPrimary()
    {
        var client = await CreateAuthorizedClientAsync("addr1@example.com", "+380501200001");

        var created = await CreateAsync(client, Body(isPrimary: false));

        created.GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        created.GetProperty("method").GetString().ShouldBe("Branch");
        (await ListAsync(client)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Create_NewPrimary_ResetsPrevious()
    {
        var client = await CreateAuthorizedClientAsync("addr2@example.com", "+380501200002");
        var first = await CreateAsync(client, Body(name: "Перша"));

        var second = await CreateAsync(client, Body(name: "Друга", isPrimary: true));

        second.GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        var list = await ListAsync(client);
        list.Single(a => a.GetProperty("id").GetGuid() == first.GetProperty("id").GetGuid())
            .GetProperty("isPrimary").GetBoolean().ShouldBeFalse();
        list[0].GetProperty("name").GetString().ShouldBe("Друга");
    }

    [Fact]
    public async Task Create_Invalid_ReturnsBadRequestWithErrors()
    {
        var client = await CreateAuthorizedClientAsync("addr3@example.com", "+380501200003");

        var response = await client.PostAsJsonAsync("/api/me/addresses",
            Body(name: "", phone: "0501234567", details: ""));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("errors").GetArrayLength().ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public async Task Create_MeetupMethod_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("addr4@example.com", "+380501200004");

        var response = await client.PostAsJsonAsync("/api/me/addresses", Body(method: "Meetup"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ListAsync(client)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Create_MoreThanTen_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("addr5@example.com", "+380501200005");

        for (var i = 1; i <= 10; i++)
            await CreateAsync(client, Body(name: $"Адреса {i}"));

        var response = await client.PostAsJsonAsync("/api/me/addresses", Body(name: "Одинадцята"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ListAsync(client)).Count.ShouldBe(10);
    }

    [Fact]
    public async Task Update_ChangesFieldsAndPrimary()
    {
        var client = await CreateAuthorizedClientAsync("addr6@example.com", "+380501200006");
        var first = await CreateAsync(client, Body(name: "Перша"));
        var second = await CreateAsync(client, Body(name: "Друга"));
        var secondId = second.GetProperty("id").GetGuid();

        var response = await client.PutAsJsonAsync($"/api/me/addresses/{secondId}",
            Body(name: "Оновлена", method: "Courier", details: "вул. Мира, 1", isPrimary: true));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("name").GetString().ShouldBe("Оновлена");
        json.GetProperty("method").GetString().ShouldBe("Courier");
        json.GetProperty("isPrimary").GetBoolean().ShouldBeTrue();

        var list = await ListAsync(client);
        list.Single(a => a.GetProperty("id").GetGuid() == first.GetProperty("id").GetGuid())
            .GetProperty("isPrimary").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Update_PrimaryWithFalse_KeepsPrimary()
    {
        var client = await CreateAuthorizedClientAsync("addr7@example.com", "+380501200007");
        var first = await CreateAsync(client, Body());

        var response = await client.PutAsJsonAsync(
            $"/api/me/addresses/{first.GetProperty("id").GetGuid()}", Body(isPrimary: false));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Update_UnknownOrForeign_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("addr8o@example.com", "+380501200008");
        var other = await CreateAuthorizedClientAsync("addr8x@example.com", "+380501200009");
        var created = await CreateAsync(owner, Body());
        var id = created.GetProperty("id").GetGuid();

        (await other.PutAsJsonAsync($"/api/me/addresses/{id}", Body())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await owner.PutAsJsonAsync($"/api/me/addresses/{Guid.NewGuid()}", Body())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_Primary_NewestBecomesPrimary()
    {
        var client = await CreateAuthorizedClientAsync("addr9@example.com", "+380501200010");
        var first = await CreateAsync(client, Body(name: "Перша"));
        await CreateAsync(client, Body(name: "Друга"));
        var third = await CreateAsync(client, Body(name: "Третя"));

        var response = await client.DeleteAsync($"/api/me/addresses/{first.GetProperty("id").GetGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var list = await ListAsync(client);
        list.Count.ShouldBe(2);
        var primary = list.Single(a => a.GetProperty("isPrimary").GetBoolean());
        primary.GetProperty("id").GetGuid().ShouldBe(third.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Delete_UnknownOrForeign_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("addr10o@example.com", "+380501200011");
        var other = await CreateAuthorizedClientAsync("addr10x@example.com", "+380501200012");
        var created = await CreateAsync(owner, Body());
        var id = created.GetProperty("id").GetGuid();

        (await other.DeleteAsync($"/api/me/addresses/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await owner.DeleteAsync($"/api/me/addresses/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(owner)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task List_IsPrivatePerUser()
    {
        var owner = await CreateAuthorizedClientAsync("addr11o@example.com", "+380501200013");
        var other = await CreateAuthorizedClientAsync("addr11x@example.com", "+380501200014");
        await CreateAsync(owner, Body());

        (await ListAsync(other)).ShouldBeEmpty();
    }
}