using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using ISL.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ISL.Domain.Entities;

namespace ISL.Tests;

public class CatalogTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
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

    private static byte[] PngBytes(int size)
    {
        var bytes = new byte[size];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    private static async Task UploadPngAsync(HttpClient client, Guid listingId)
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(PngBytes(100)), "file", "a.png");

        var response = await client.PostAsync($"/api/me/listings/{listingId}/images", form);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<Guid> CreateDraftAsync(
        HttpClient client,
        string title,
        int categoryId = LeafCategoryId,
        string description = "",
        string condition = "Used",
        decimal? price = 1500,
        bool negotiable = false,
        string city = "Київ",
        bool delivery = true,
        bool safeDeal = true)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId,
            title,
            description,
            condition,
            price = negotiable ? null : price,
            isNegotiable = negotiable,
            city,
            deliveryAvailable = delivery,
            safeDealAvailable = safeDeal
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        var json = await created.Content.ReadFromJsonAsync<JsonElement>();
        var id = json.GetProperty("id").GetGuid();
        await UploadPngAsync(client, id);

        return id;
    }

    private static async Task<Guid> PublishAsync(
        HttpClient client,
        string title,
        int categoryId = LeafCategoryId,
        string description = "",
        string condition = "Used",
        decimal? price = 1500,
        bool negotiable = false,
        string city = "Київ",
        bool delivery = true,
        bool safeDeal = true)
    {
        var id = await CreateDraftAsync(client, title, categoryId, description, condition,
            price, negotiable, city, delivery, safeDeal);

        var published = await client.PostAsync($"/api/me/listings/{id}/publish", null);
        published.StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private async Task<int> GetOtherLeafIdAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Categories
            .Where(c => c.ParentId != null && c.ParentId != RootCategoryId)
            .Select(c => c.Id)
            .FirstAsync();
    }

    private async Task<JsonElement> GetCatalogAsync(string queryString)
    {
        var client = factory.CreateClient();
        var response = await client.GetAsync($"/api/listings?{queryString}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<string?> Titles(JsonElement json) =>
        json.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("title").GetString())
            .ToList();

    [Fact]
    public async Task Search_WithoutToken_ReturnsOnlyPublished()
    {
        var seller = await CreateAuthorizedClientAsync("catalog1@example.com", "+380501170001");
        await PublishAsync(seller, "Pubmark1 опубліковане");
        await CreateDraftAsync(seller, "Pubmark1 чернетка");

        var archivedId = await PublishAsync(seller, "Pubmark1 архівне");
        (await seller.PostAsync($"/api/me/listings/{archivedId}/deactivate", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await GetCatalogAsync("search=pubmark1");

        json.GetProperty("total").GetInt32().ShouldBe(1);
        Titles(json).ShouldBe(["Pubmark1 опубліковане"]);
    }

    [Fact]
    public async Task Search_ByTitleAndDescription_IsCaseInsensitive()
    {
        var seller = await CreateAuthorizedClientAsync("catalog2@example.com", "+380501170002");
        await PublishAsync(seller, "Textmark2 у назві");
        await PublishAsync(seller, "Інша назва", description: "Опис містить TEXTMARK2 тут");
        await PublishAsync(seller, "Зовсім інше");

        var json = await GetCatalogAsync("search=TextMark2");

        json.GetProperty("total").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Search_MultipleWords_RequiresAllWords()
    {
        var seller = await CreateAuthorizedClientAsync("catalog3@example.com", "+380501170003");
        await PublishAsync(seller, "Wordmark3 червоний велосипед");
        await PublishAsync(seller, "Wordmark3 синій самокат");

        var json = await GetCatalogAsync("search=wordmark3%20велосипед");

        json.GetProperty("total").GetInt32().ShouldBe(1);
        Titles(json).ShouldBe(["Wordmark3 червоний велосипед"]);
    }

    [Fact]
    public async Task Search_ByPriceRange_ExcludesOutsideAndNegotiable()
    {
        var seller = await CreateAuthorizedClientAsync("catalog4@example.com", "+380501170004");
        await PublishAsync(seller, "Pricemark4 дешево", price: 500);
        await PublishAsync(seller, "Pricemark4 середньо", price: 1500);
        await PublishAsync(seller, "Pricemark4 дорого", price: 3000);
        await PublishAsync(seller, "Pricemark4 договірна", negotiable: true);

        var json = await GetCatalogAsync("search=pricemark4&priceFrom=1000&priceTo=2000");

        Titles(json).ShouldBe(["Pricemark4 середньо"]);
    }

    [Fact]
    public async Task Search_ByCondition_ReturnsMatching()
    {
        var seller = await CreateAuthorizedClientAsync("catalog5@example.com", "+380501170005");
        await PublishAsync(seller, "Condmark5 нове", condition: "New");
        await PublishAsync(seller, "Condmark5 вживане", condition: "Used");

        var json = await GetCatalogAsync("search=condmark5&condition=New");

        Titles(json).ShouldBe(["Condmark5 нове"]);
    }

    [Fact]
    public async Task Search_ByCity_IsCaseInsensitive()
    {
        var seller = await CreateAuthorizedClientAsync("catalog6@example.com", "+380501170006");
        await PublishAsync(seller, "Citymark6 київ", city: "Київ");
        await PublishAsync(seller, "Citymark6 львів", city: "Львів");

        var json = await GetCatalogAsync("search=citymark6&city=%D0%BB%D1%8C%D0%B2%D1%96%D0%B2");

        Titles(json).ShouldBe(["Citymark6 львів"]);
    }

    [Fact]
    public async Task Search_DeliveryFilter_OnlyAppliesWhenTrue()
    {
        var seller = await CreateAuthorizedClientAsync("catalog7@example.com", "+380501170007");
        await PublishAsync(seller, "Delmark7 з доставкою", delivery: true);
        await PublishAsync(seller, "Delmark7 без доставки", delivery: false);

        var withDelivery = await GetCatalogAsync("search=delmark7&delivery=true");
        var notFiltered = await GetCatalogAsync("search=delmark7&delivery=false");

        Titles(withDelivery).ShouldBe(["Delmark7 з доставкою"]);
        notFiltered.GetProperty("total").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Search_SafeDealFilter_ReturnsOnlySafeDeal()
    {
        var seller = await CreateAuthorizedClientAsync("catalog8@example.com", "+380501170008");
        await PublishAsync(seller, "Safemark8 безпечна", safeDeal: true);
        await PublishAsync(seller, "Safemark8 звичайна", safeDeal: false);

        var json = await GetCatalogAsync("search=safemark8&safeDeal=true");

        Titles(json).ShouldBe(["Safemark8 безпечна"]);
    }

    [Fact]
    public async Task Search_ByParentCategory_IncludesChildCategories()
    {
        var seller = await CreateAuthorizedClientAsync("catalog9@example.com", "+380501170009");
        var otherLeafId = await GetOtherLeafIdAsync();
        await PublishAsync(seller, "Catmark9 у підкатегорії", categoryId: LeafCategoryId);
        await PublishAsync(seller, "Catmark9 в іншій", categoryId: otherLeafId);

        var byParent = await GetCatalogAsync($"search=catmark9&categoryId={RootCategoryId}");
        var byLeaf = await GetCatalogAsync($"search=catmark9&categoryId={LeafCategoryId}");

        Titles(byParent).ShouldBe(["Catmark9 у підкатегорії"]);
        Titles(byLeaf).ShouldBe(["Catmark9 у підкатегорії"]);
    }

    [Fact]
    public async Task Search_UnknownCategory_ReturnsEmpty()
    {
        var seller = await CreateAuthorizedClientAsync("catalog10@example.com", "+380501170010");
        await PublishAsync(seller, "Unkmark10 оголошення");

        var json = await GetCatalogAsync("search=unkmark10&categoryId=999999");

        json.GetProperty("total").GetInt32().ShouldBe(0);
        json.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Search_SortByPrice_PutsNegotiableLast()
    {
        var seller = await CreateAuthorizedClientAsync("catalog11@example.com", "+380501170011");
        await PublishAsync(seller, "Sortmark11 3000", price: 3000);
        await PublishAsync(seller, "Sortmark11 500", price: 500);
        await PublishAsync(seller, "Sortmark11 договірна", negotiable: true);
        await PublishAsync(seller, "Sortmark11 1500", price: 1500);

        var asc = await GetCatalogAsync("search=sortmark11&sort=PriceAsc");
        var desc = await GetCatalogAsync("search=sortmark11&sort=PriceDesc");

        Titles(asc).ShouldBe(["Sortmark11 500", "Sortmark11 1500", "Sortmark11 3000", "Sortmark11 договірна"]);
        Titles(desc).ShouldBe(["Sortmark11 3000", "Sortmark11 1500", "Sortmark11 500", "Sortmark11 договірна"]);
    }

    [Fact]
    public async Task Search_DefaultSort_ReturnsNewestFirst()
    {
        var seller = await CreateAuthorizedClientAsync("catalog12@example.com", "+380501170012");
        await PublishAsync(seller, "Newmark12 перше");
        await PublishAsync(seller, "Newmark12 друге");
        await PublishAsync(seller, "Newmark12 третє");

        var json = await GetCatalogAsync("search=newmark12");

        Titles(json).ShouldBe(["Newmark12 третє", "Newmark12 друге", "Newmark12 перше"]);
    }

    [Fact]
    public async Task Search_Pagination_ReturnsRequestedPage()
    {
        var seller = await CreateAuthorizedClientAsync("catalog13@example.com", "+380501170013");
        await PublishAsync(seller, "Pagemark13 перше");
        await PublishAsync(seller, "Pagemark13 друге");
        await PublishAsync(seller, "Pagemark13 третє");

        var json = await GetCatalogAsync("search=pagemark13&page=2&pageSize=2");

        json.GetProperty("total").GetInt32().ShouldBe(3);
        json.GetProperty("page").GetInt32().ShouldBe(2);
        json.GetProperty("pageSize").GetInt32().ShouldBe(2);
        Titles(json).ShouldBe(["Pagemark13 перше"]);
    }

    [Fact]
    public async Task Search_InvalidPaging_IsClamped()
    {
        var json = await GetCatalogAsync("page=0&pageSize=1000");

        json.GetProperty("page").GetInt32().ShouldBe(1);
        json.GetProperty("pageSize").GetInt32().ShouldBe(50);
    }

    [Fact]
    public async Task Search_Item_ContainsMainImageAndPublishedAt()
    {
        var seller = await CreateAuthorizedClientAsync("catalog14@example.com", "+380501170014");
        await PublishAsync(seller, "Imgmark14 з фото");

        var json = await GetCatalogAsync("search=imgmark14");

        var item = json.GetProperty("items")[0];
        item.GetProperty("mainImageUrl").GetString().ShouldNotBeNullOrWhiteSpace();
        item.GetProperty("publishedAt").GetDateTime().ShouldBeGreaterThan(DateTime.UtcNow.AddMinutes(-5));
    }
    
        private async Task SetLastSeenAsync(Guid userId, DateTime lastSeenAt)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        user.LastSeenAt = lastSeenAt;
        await db.SaveChangesAsync();
    }

    private static async Task UpdateProfileAsync(HttpClient client, string city, bool showPhone, bool showLastSeen)
    {
        var response = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "Тест",
            lastName = "Тестовий",
            city,
            about = (string?)null,
            showPhone,
            showLastSeen
        });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Get_Published_ReturnsFullCardWithoutPhone()
    {
        var seller = await CreateAuthorizedClientAsync("catalog15@example.com", "+380501170015");
        await UpdateProfileAsync(seller, "Дніпро", showPhone: true, showLastSeen: false);
        var id = await PublishAsync(seller, "Cardmark15 коляска", description: "Опис картки");

        var response = await factory.CreateClient().GetAsync($"/api/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("title").GetString().ShouldBe("Cardmark15 коляска");
        json.GetProperty("description").GetString().ShouldBe("Опис картки");
        json.GetProperty("images").GetArrayLength().ShouldBe(1);

        var path = json.GetProperty("categoryPath");
        path.GetArrayLength().ShouldBe(2);
        path[0].GetProperty("id").GetInt32().ShouldBe(RootCategoryId);
        path[1].GetProperty("id").GetInt32().ShouldBe(LeafCategoryId);

        var sellerJson = json.GetProperty("seller");
        sellerJson.GetProperty("firstName").GetString().ShouldBe("Тест");
        sellerJson.GetProperty("city").GetString().ShouldBe("Дніпро");
        sellerJson.GetProperty("showPhone").GetBoolean().ShouldBeTrue();
        sellerJson.TryGetProperty("phone", out _).ShouldBeFalse();
        sellerJson.TryGetProperty("email", out _).ShouldBeFalse();
    }

    [Fact]
    public async Task Get_Draft_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("catalog16@example.com", "+380501170016");
        var id = await CreateDraftAsync(seller, "Cardmark16 чернетка");

        var response = await factory.CreateClient().GetAsync($"/api/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_Archived_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("catalog17@example.com", "+380501170017");
        var id = await PublishAsync(seller, "Cardmark17 архів");
        (await seller.PostAsync($"/api/me/listings/{id}/deactivate", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await factory.CreateClient().GetAsync($"/api/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_UnknownId_ReturnsNotFound()
    {
        var response = await factory.CreateClient().GetAsync($"/api/listings/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Get_SellerShowLastSeenFalse_HidesLastSeen()
    {
        var seller = await CreateAuthorizedClientAsync("catalog18@example.com", "+380501170018");
        await UpdateProfileAsync(seller, "Київ", showPhone: false, showLastSeen: false);
        var id = await PublishAsync(seller, "Cardmark18 приховано");

        var first = await (await factory.CreateClient().GetAsync($"/api/listings/{id}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var sellerId = first.GetProperty("seller").GetProperty("id").GetGuid();
        await SetLastSeenAsync(sellerId, DateTime.UtcNow);

        var json = await (await factory.CreateClient().GetAsync($"/api/listings/{id}"))
            .Content.ReadFromJsonAsync<JsonElement>();

        json.GetProperty("seller").GetProperty("lastSeenAt").ValueKind.ShouldBe(JsonValueKind.Null);
        json.GetProperty("seller").GetProperty("showPhone").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Get_SellerShowLastSeenTrue_ReturnsLastSeen()
    {
        var seller = await CreateAuthorizedClientAsync("catalog19@example.com", "+380501170019");
        await UpdateProfileAsync(seller, "Київ", showPhone: false, showLastSeen: true);
        var id = await PublishAsync(seller, "Cardmark19 видно");

        var first = await (await factory.CreateClient().GetAsync($"/api/listings/{id}"))
            .Content.ReadFromJsonAsync<JsonElement>();
        var sellerId = first.GetProperty("seller").GetProperty("id").GetGuid();
        await SetLastSeenAsync(sellerId, DateTime.UtcNow);

        var json = await (await factory.CreateClient().GetAsync($"/api/listings/{id}"))
            .Content.ReadFromJsonAsync<JsonElement>();

        json.GetProperty("seller").GetProperty("lastSeenAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
    }
    
        private async Task<int> GetLeafIdFromEndAsync(int skip)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Categories
            .Where(c => c.ParentId != null)
            .OrderByDescending(c => c.Id)
            .Skip(skip)
            .Select(c => c.Id)
            .FirstAsync();
    }

    private async Task<JsonElement> GetSimilarJsonAsync(Guid id)
    {
        var response = await factory.CreateClient().GetAsync($"/api/listings/{id}/similar");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task Similar_ReturnsSameCategoryNewestFirstExcludingCurrent()
    {
        var seller = await CreateAuthorizedClientAsync("catalog20@example.com", "+380501170020");
        var leafId = await GetLeafIdFromEndAsync(0);
        var otherLeafId = await GetLeafIdFromEndAsync(1);

        var first = await PublishAsync(seller, "Simmark20 перше", categoryId: leafId);
        await PublishAsync(seller, "Simmark20 друге", categoryId: leafId);
        await PublishAsync(seller, "Simmark20 третє", categoryId: leafId);
        await PublishAsync(seller, "Simmark20 інша категорія", categoryId: otherLeafId);

        var json = await GetSimilarJsonAsync(first);

        var titles = json.EnumerateArray().Select(i => i.GetProperty("title").GetString()).ToList();
        titles.ShouldBe(["Simmark20 третє", "Simmark20 друге"]);
    }

    [Fact]
    public async Task Similar_ReturnsAtMostFive()
    {
        var seller = await CreateAuthorizedClientAsync("catalog21@example.com", "+380501170021");
        var leafId = await GetLeafIdFromEndAsync(2);

        var first = await PublishAsync(seller, "Simmark21 0", categoryId: leafId);
        for (var i = 1; i <= 6; i++)
            await PublishAsync(seller, $"Simmark21 {i}", categoryId: leafId);

        var json = await GetSimilarJsonAsync(first);

        json.GetArrayLength().ShouldBe(5);
    }

    [Fact]
    public async Task Similar_ExcludesDraftsAndArchived()
    {
        var seller = await CreateAuthorizedClientAsync("catalog22@example.com", "+380501170022");
        var leafId = await GetLeafIdFromEndAsync(3);

        var current = await PublishAsync(seller, "Simmark22 поточне", categoryId: leafId);
        await CreateDraftAsync(seller, "Simmark22 чернетка", categoryId: leafId);

        var archivedId = await PublishAsync(seller, "Simmark22 архів", categoryId: leafId);
        (await seller.PostAsync($"/api/me/listings/{archivedId}/deactivate", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await GetSimilarJsonAsync(current);

        json.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Similar_ForDraft_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("catalog23@example.com", "+380501170023");
        var id = await CreateDraftAsync(seller, "Simmark23 чернетка");

        var response = await factory.CreateClient().GetAsync($"/api/listings/{id}/similar");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Similar_ForUnknownId_ReturnsNotFound()
    {
        var response = await factory.CreateClient().GetAsync($"/api/listings/{Guid.NewGuid()}/similar");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
    
        private async Task<Dictionary<int, int>> GetCountsAsync(string queryString)
    {
        var response = await factory.CreateClient().GetAsync($"/api/listings/category-counts?{queryString}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();

        return json.EnumerateArray().ToDictionary(
            i => i.GetProperty("categoryId").GetInt32(),
            i => i.GetProperty("count").GetInt32());
    }

    private async Task<int> GetSiblingLeafIdAsync()
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await db.Categories
            .Where(c => c.ParentId == RootCategoryId && c.Id != LeafCategoryId)
            .Select(c => c.Id)
            .FirstAsync();
    }

    [Fact]
    public async Task CategoryCounts_CountsLeafAndParent_ExcludesDraftsAndArchived()
    {
        var seller = await CreateAuthorizedClientAsync("catalog24@example.com", "+380501170024");
        await PublishAsync(seller, "Countmark24 перше");
        await PublishAsync(seller, "Countmark24 друге");
        await CreateDraftAsync(seller, "Countmark24 чернетка");

        var archivedId = await PublishAsync(seller, "Countmark24 архів");
        (await seller.PostAsync($"/api/me/listings/{archivedId}/deactivate", null))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var counts = await GetCountsAsync("search=countmark24");

        counts.Count.ShouldBe(2);
        counts[LeafCategoryId].ShouldBe(2);
        counts[RootCategoryId].ShouldBe(2);
    }

    [Fact]
    public async Task CategoryCounts_ParentSumsChildren()
    {
        var seller = await CreateAuthorizedClientAsync("catalog25@example.com", "+380501170025");
        var siblingId = await GetSiblingLeafIdAsync();
        await PublishAsync(seller, "Countmark25 а", categoryId: LeafCategoryId);
        await PublishAsync(seller, "Countmark25 б", categoryId: siblingId);
        await PublishAsync(seller, "Countmark25 в", categoryId: siblingId);

        var counts = await GetCountsAsync("search=countmark25");

        counts[LeafCategoryId].ShouldBe(1);
        counts[siblingId].ShouldBe(2);
        counts[RootCategoryId].ShouldBe(3);
    }

    [Fact]
    public async Task CategoryCounts_NoMatches_ReturnsEmptyList()
    {
        var counts = await GetCountsAsync("search=countmark26nomatch");

        counts.Count.ShouldBe(0);
    }
}