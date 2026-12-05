using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using ISL.Domain.Entities;
using ISL.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Tests;

public class ListingTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»
    private const int RootCategoryId = 1;   // «Дитячий світ»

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
    public async Task Create_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_ValidDraft_ReturnsCreatedDraft()
    {
        var client = await CreateAuthorizedClientAsync("listing1@example.com", "+380501160001");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Коляска 2 в 1",
            description = "Стан гарний",
            condition = "Used",
            price = 3000,
            attributes = new Dictionary<string, string> { ["Колір"] = "Сірий" }
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldNotBeNull();

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Draft");
        json.GetProperty("condition").GetString().ShouldBe("Used");
        json.GetProperty("price").GetDecimal().ShouldBe(3000m);
        json.GetProperty("attributes").GetProperty("Колір").GetString().ShouldBe("Сірий");
        json.GetProperty("images").GetArrayLength().ShouldBe(0);
        json.GetProperty("publishedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_Negotiable_StoresNullPrice()
    {
        var client = await CreateAuthorizedClientAsync("listing2@example.com", "+380501160002");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Коляска",
            price = 3000,
            isNegotiable = true
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("isNegotiable").GetBoolean().ShouldBeTrue();
        json.GetProperty("price").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_EmptyCity_TakesCityFromProfile()
    {
        var client = await CreateAuthorizedClientAsync("listing3@example.com", "+380501160003");

        var update = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "Тест",
            lastName = "Тестовий",
            city = "Дніпро",
            about = (string?)null,
            showPhone = false,
            showLastSeen = true
        });
        update.StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("city").GetString().ShouldBe("Дніпро");
    }

    [Fact]
    public async Task Create_ParentCategory_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing4@example.com", "+380501160004");

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = RootCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_UnknownCategory_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing5@example.com", "+380501160005");

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = 99999 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_NegativePrice_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing6@example.com", "+380501160006");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            price = -5
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_TooLongTitle_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing7@example.com", "+380501160007");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = new string('а', 71)
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Get_OwnListing_ReturnsOk()
    {
        var client = await CreateAuthorizedClientAsync("listing8@example.com", "+380501160008");

        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Моя річ"
        });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var response = await client.GetAsync($"/api/me/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("title").GetString().ShouldBe("Моя річ");
    }

    [Fact]
    public async Task Get_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing9@example.com", "+380501160009");
        var other = await CreateAuthorizedClientAsync("listing10@example.com", "+380501160010");

        var created = await owner.PostAsJsonAsync("/api/me/listings", new { categoryId = LeafCategoryId });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var response = await other.GetAsync($"/api/me/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
    
        private static async Task<Guid> CreateDraftAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Стара назва",
            price = 1000
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Update_OwnDraft_ReturnsUpdatedListing()
    {
        var client = await CreateAuthorizedClientAsync("listing11@example.com", "+380501160011");
        var id = await CreateDraftAsync(client);

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}", new
        {
            categoryId = LeafCategoryId,
            title = "Нова назва",
            description = "Новий опис",
            condition = "New",
            price = 2500,
            acceptsExchange = true,
            city = "Львів",
            deliveryAvailable = false,
            safeDealAvailable = true
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("title").GetString().ShouldBe("Нова назва");
        json.GetProperty("description").GetString().ShouldBe("Новий опис");
        json.GetProperty("condition").GetString().ShouldBe("New");
        json.GetProperty("price").GetDecimal().ShouldBe(2500m);
        json.GetProperty("acceptsExchange").GetBoolean().ShouldBeTrue();
        json.GetProperty("city").GetString().ShouldBe("Львів");
        json.GetProperty("deliveryAvailable").GetBoolean().ShouldBeFalse();
        json.GetProperty("status").GetString().ShouldBe("Draft");

        var get = await client.GetFromJsonAsync<JsonElement>($"/api/me/listings/{id}");
        get.GetProperty("title").GetString().ShouldBe("Нова назва");
    }

    [Fact]
    public async Task Update_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync($"/api/me/listings/{Guid.NewGuid()}",
            new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Update_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing12@example.com", "+380501160012");
        var other = await CreateAuthorizedClientAsync("listing13@example.com", "+380501160013");
        var id = await CreateDraftAsync(owner);

        var response = await other.PutAsJsonAsync($"/api/me/listings/{id}",
            new { categoryId = LeafCategoryId, title = "Чужа правка" });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_UnknownListing_ReturnsNotFound()
    {
        var client = await CreateAuthorizedClientAsync("listing14@example.com", "+380501160014");

        var response = await client.PutAsJsonAsync($"/api/me/listings/{Guid.NewGuid()}",
            new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_ParentCategory_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing15@example.com", "+380501160015");
        var id = await CreateDraftAsync(client);

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}",
            new { categoryId = RootCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_SoldListing_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing16@example.com", "+380501160016");
        var id = await CreateDraftAsync(client);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.SingleAsync(l => l.Id == id);
            listing.Status = ListingStatus.Sold;
            await db.SaveChangesAsync();
        }

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}",
            new { categoryId = LeafCategoryId, title = "Спроба зміни" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }
}