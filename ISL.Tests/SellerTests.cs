using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using ISL.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Tests;

public class SellerTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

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

    private static async Task UpdateNameAsync(HttpClient client, string firstName, string lastName)
    {
        var response = await client.PutAsJsonAsync("/api/me", new
        {
            firstName,
            lastName,
            city = "Київ",
            about = (string?)null,
            showPhone = false,
            showLastSeen = true
        });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static byte[] PngBytes(int size)
    {
        var bytes = new byte[size];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    private static async Task<Guid> CreateDraftAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Коляска",
            condition = "Used",
            price = 1500,
            city = "Київ"
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(PngBytes(100)), "file", "a.png");
        var upload = await client.PostAsync($"/api/me/listings/{id}/images", form);
        upload.StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private static async Task<Guid> PublishAsync(HttpClient client)
    {
        var id = await CreateDraftAsync(client);

        var published = await client.PostAsync($"/api/me/listings/{id}/publish", null);
        published.StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private async Task<HttpClient> CreateSellerAsync(
        string email, string phone, string firstName, string lastName, int published)
    {
        var client = await CreateAuthorizedClientAsync(email, phone);
        await UpdateNameAsync(client, firstName, lastName);

        for (var i = 0; i < published; i++)
            await PublishAsync(client);

        return client;
    }

    private async Task<JsonElement> GetSellersAsync(string queryString)
    {
        var response = await factory.CreateClient().GetAsync($"/api/sellers?{queryString}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<string?> FirstNames(JsonElement json) =>
        json.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("firstName").GetString())
            .ToList();

    [Fact]
    public async Task Search_ReturnsOnlySellersWithPublishedListings()
    {
        await CreateSellerAsync("seller1a@example.com", "+380501190001", "Активний", "Sellonly", published: 1);

        var draftOnly = await CreateAuthorizedClientAsync("seller1b@example.com", "+380501190002");
        await UpdateNameAsync(draftOnly, "Чернетка", "Sellonly");
        await CreateDraftAsync(draftOnly);

        var archived = await CreateAuthorizedClientAsync("seller1c@example.com", "+380501190003");
        await UpdateNameAsync(archived, "Архівний", "Sellonly");
        var archivedId = await PublishAsync(archived);
        (await archived.PostAsync($"/api/me/listings/{archivedId}/deactivate", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var noListings = await CreateAuthorizedClientAsync("seller1d@example.com", "+380501190004");
        await UpdateNameAsync(noListings, "Порожній", "Sellonly");

        var json = await GetSellersAsync("search=sellonly");

        json.GetProperty("total").GetInt32().ShouldBe(1);
        FirstNames(json).ShouldBe(["Активний"]);
    }

    [Fact]
    public async Task Search_ByName_IsCaseInsensitiveAndMatchesFullName()
    {
        await CreateSellerAsync("seller2a@example.com", "+380501190005", "Олена", "Sellfull", published: 1);

        var byLastName = await GetSellersAsync("search=SELLFULL");
        var byFullName = await GetSellersAsync($"search={Uri.EscapeDataString("ОЛЕНА sellfull")}");
        var noMatch = await GetSellersAsync($"search={Uri.EscapeDataString("Олена sellother")}");

        byLastName.GetProperty("total").GetInt32().ShouldBe(1);
        byFullName.GetProperty("total").GetInt32().ShouldBe(1);
        noMatch.GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Search_ListingsCount_CountsOnlyPublished()
    {
        var seller = await CreateSellerAsync("seller3a@example.com", "+380501190006", "Лічильник", "Sellcount", published: 2);
        await CreateDraftAsync(seller);

        var json = await GetSellersAsync("search=sellcount");

        json.GetProperty("items")[0].GetProperty("listingsCount").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Search_SortByListings_OrdersByCountDescending()
    {
        await CreateSellerAsync("seller4a@example.com", "+380501190007", "Один", "Sellsort", published: 1);
        await CreateSellerAsync("seller4b@example.com", "+380501190008", "Три", "Sellsort", published: 3);
        await CreateSellerAsync("seller4c@example.com", "+380501190009", "Два", "Sellsort", published: 2);

        var json = await GetSellersAsync("search=sellsort&sort=Listings");

        FirstNames(json).ShouldBe(["Три", "Два", "Один"]);
    }

    [Fact]
    public async Task Search_DefaultSort_ReturnsNewestRegisteredFirst()
    {
        await CreateSellerAsync("seller5a@example.com", "+380501190010", "Перший", "Sellnew", published: 1);
        await CreateSellerAsync("seller5b@example.com", "+380501190011", "Другий", "Sellnew", published: 1);
        await CreateSellerAsync("seller5c@example.com", "+380501190012", "Третій", "Sellnew", published: 1);

        var json = await GetSellersAsync("search=sellnew");

        FirstNames(json).ShouldBe(["Третій", "Другий", "Перший"]);
    }

    [Fact]
    public async Task Search_Pagination_ReturnsRequestedPage()
    {
        await CreateSellerAsync("seller6a@example.com", "+380501190013", "Перший", "Sellpage", published: 1);
        await CreateSellerAsync("seller6b@example.com", "+380501190014", "Другий", "Sellpage", published: 1);
        await CreateSellerAsync("seller6c@example.com", "+380501190015", "Третій", "Sellpage", published: 1);

        var json = await GetSellersAsync("search=sellpage&page=2&pageSize=2");

        json.GetProperty("total").GetInt32().ShouldBe(3);
        json.GetProperty("page").GetInt32().ShouldBe(2);
        json.GetProperty("pageSize").GetInt32().ShouldBe(2);
        FirstNames(json).ShouldBe(["Перший"]);
    }

    [Fact]
    public async Task Search_InvalidPaging_IsClamped()
    {
        var json = await GetSellersAsync("page=0&pageSize=1000");

        json.GetProperty("page").GetInt32().ShouldBe(1);
        json.GetProperty("pageSize").GetInt32().ShouldBe(50);
    }

    [Fact]
    public async Task Search_DoesNotExposeContacts()
    {
        await CreateSellerAsync("seller7a@example.com", "+380501190016", "Контакти", "Sellprivacy", published: 1);

        var json = await GetSellersAsync("search=sellprivacy");

        var item = json.GetProperty("items")[0];
        item.TryGetProperty("email", out _).ShouldBeFalse();
        item.TryGetProperty("phone", out _).ShouldBeFalse();
        item.TryGetProperty("phoneNumber", out _).ShouldBeFalse();
        item.GetProperty("memberSince").GetDateTime().ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-10));
    }
    
        private async Task<Guid> GetUserIdAsync(string email)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Users
            .Where(u => u.Email == email)
            .Select(u => u.Id)
            .SingleAsync();
    }

    private static async Task<Guid> PublishTitledAsync(HttpClient client, string title, int price = 1500)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title,
            condition = "Used",
            price,
            city = "Київ"
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(PngBytes(100)), "file", "a.png");
        (await client.PostAsync($"/api/me/listings/{id}/images", form)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.PostAsync($"/api/me/listings/{id}/publish", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private static async Task<JsonElement> GetUserListingsAsync(HttpClient client, Guid userId, string queryString = "")
    {
        var response = await client.GetAsync($"/api/users/{userId}/listings?{queryString}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<string?> TitlesOf(JsonElement json) =>
        json.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("title").GetString())
            .ToList();

    [Fact]
    public async Task UserListings_ReturnsOnlyThatSellersPublishedNewestFirst()
    {
        var seller = await CreateAuthorizedClientAsync("seller8a@example.com", "+380501190017");
        var other = await CreateAuthorizedClientAsync("seller8b@example.com", "+380501190018");

        await PublishTitledAsync(seller, "Usermark8 перше");
        await PublishTitledAsync(seller, "Usermark8 друге");
        await CreateDraftAsync(seller);

        var archivedId = await PublishTitledAsync(seller, "Usermark8 архів");
        (await seller.PostAsync($"/api/me/listings/{archivedId}/deactivate", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        await PublishTitledAsync(other, "Usermark8 чуже");

        var sellerId = await GetUserIdAsync("seller8a@example.com");
        var json = await GetUserListingsAsync(factory.CreateClient(), sellerId);

        json.GetProperty("total").GetInt32().ShouldBe(2);
        TitlesOf(json).ShouldBe(["Usermark8 друге", "Usermark8 перше"]);
    }

    [Fact]
    public async Task UserListings_UnknownUser_ReturnsNotFound()
    {
        var response = await factory.CreateClient().GetAsync($"/api/users/{Guid.NewGuid()}/listings");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task UserListings_UserWithoutPublished_ReturnsEmptyList()
    {
        var user = await CreateAuthorizedClientAsync("seller9a@example.com", "+380501190019");
        await CreateDraftAsync(user);

        var userId = await GetUserIdAsync("seller9a@example.com");
        var json = await GetUserListingsAsync(factory.CreateClient(), userId);

        json.GetProperty("total").GetInt32().ShouldBe(0);
        json.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task UserListings_SortByPrice_AndPagination()
    {
        var seller = await CreateAuthorizedClientAsync("seller10a@example.com", "+380501190020");
        await PublishTitledAsync(seller, "Usermark10 3000", price: 3000);
        await PublishTitledAsync(seller, "Usermark10 500", price: 500);
        await PublishTitledAsync(seller, "Usermark10 1500", price: 1500);

        var sellerId = await GetUserIdAsync("seller10a@example.com");
        var client = factory.CreateClient();

        var asc = await GetUserListingsAsync(client, sellerId, "sort=PriceAsc");
        var secondPage = await GetUserListingsAsync(client, sellerId, "page=2&pageSize=2");

        TitlesOf(asc).ShouldBe(["Usermark10 500", "Usermark10 1500", "Usermark10 3000"]);
        secondPage.GetProperty("total").GetInt32().ShouldBe(3);
        secondPage.GetProperty("page").GetInt32().ShouldBe(2);
        TitlesOf(secondPage).ShouldBe(["Usermark10 3000"]);
    }

    [Fact]
    public async Task UserListings_SearchWithinSellersListings()
    {
        var seller = await CreateAuthorizedClientAsync("seller11a@example.com", "+380501190021");
        await PublishTitledAsync(seller, "Usermark11 велосипед");
        await PublishTitledAsync(seller, "Usermark11 самокат");

        var sellerId = await GetUserIdAsync("seller11a@example.com");
        var json = await GetUserListingsAsync(
            factory.CreateClient(), sellerId, $"search={Uri.EscapeDataString("велосипед")}");

        TitlesOf(json).ShouldBe(["Usermark11 велосипед"]);
    }

    [Fact]
    public async Task UserListings_Authorized_MarksFavorites()
    {
        var seller = await CreateAuthorizedClientAsync("seller12a@example.com", "+380501190022");
        var buyer = await CreateAuthorizedClientAsync("seller12b@example.com", "+380501190023");
        var liked = await PublishTitledAsync(seller, "Usermark12 обране");
        await PublishTitledAsync(seller, "Usermark12 звичайне");
        (await buyer.PutAsync($"/api/me/favorites/{liked}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var sellerId = await GetUserIdAsync("seller12a@example.com");
        var forBuyer = await GetUserListingsAsync(buyer, sellerId);
        var forGuest = await GetUserListingsAsync(factory.CreateClient(), sellerId);

        var buyerItems = forBuyer.GetProperty("items").EnumerateArray().ToList();
        buyerItems.Single(i => i.GetProperty("id").GetGuid() == liked)
            .GetProperty("isFavorite").GetBoolean().ShouldBeTrue();
        buyerItems.Count(i => i.GetProperty("isFavorite").GetBoolean()).ShouldBe(1);

        forGuest.GetProperty("items").EnumerateArray()
            .All(i => !i.GetProperty("isFavorite").GetBoolean()).ShouldBeTrue();
    }
}