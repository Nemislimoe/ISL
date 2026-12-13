using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class FavoriteTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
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

    private static byte[] PngBytes(int size)
    {
        var bytes = new byte[size];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    private static async Task<Guid> CreateDraftAsync(HttpClient client, string title)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title,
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

    private static async Task<Guid> PublishAsync(HttpClient client, string title)
    {
        var id = await CreateDraftAsync(client, title);

        var published = await client.PostAsync($"/api/me/listings/{id}/publish", null);
        published.StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private static async Task<JsonElement> GetFavoritesAsync(HttpClient client, string queryString = "")
    {
        var response = await client.GetAsync($"/api/me/favorites?{queryString}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<string?> Titles(JsonElement json) =>
        json.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("title").GetString())
            .ToList();

    [Fact]
    public async Task Favorites_WithoutToken_ReturnUnauthorized()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();

        (await client.GetAsync("/api/me/favorites")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PutAsync($"/api/me/favorites/{id}", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.DeleteAsync($"/api/me/favorites/{id}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Add_Published_AppearsInList()
    {
        var seller = await CreateAuthorizedClientAsync("fav1s@example.com", "+380501180001");
        var buyer = await CreateAuthorizedClientAsync("fav1b@example.com", "+380501180002");
        var id = await PublishAsync(seller, "Favmark1 коляска");

        var response = await buyer.PutAsync($"/api/me/favorites/{id}", null);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var json = await GetFavoritesAsync(buyer);
        json.GetProperty("total").GetInt32().ShouldBe(1);
        Titles(json).ShouldBe(["Favmark1 коляска"]);
        json.GetProperty("items")[0].GetProperty("id").GetGuid().ShouldBe(id);
    }

    [Fact]
    public async Task Add_Twice_IsIdempotent()
    {
        var seller = await CreateAuthorizedClientAsync("fav2s@example.com", "+380501180003");
        var buyer = await CreateAuthorizedClientAsync("fav2b@example.com", "+380501180004");
        var id = await PublishAsync(seller, "Favmark2 коляска");

        (await buyer.PutAsync($"/api/me/favorites/{id}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await buyer.PutAsync($"/api/me/favorites/{id}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var json = await GetFavoritesAsync(buyer);
        json.GetProperty("total").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Add_OwnListing_ReturnsBadRequest()
    {
        var seller = await CreateAuthorizedClientAsync("fav3s@example.com", "+380501180005");
        var id = await PublishAsync(seller, "Favmark3 власне");

        var response = await seller.PutAsync($"/api/me/favorites/{id}", null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetFavoritesAsync(seller)).GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Add_DraftOrUnknown_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("fav4s@example.com", "+380501180006");
        var buyer = await CreateAuthorizedClientAsync("fav4b@example.com", "+380501180007");
        var draftId = await CreateDraftAsync(seller, "Favmark4 чернетка");

        (await buyer.PutAsync($"/api/me/favorites/{draftId}", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.PutAsync($"/api/me/favorites/{Guid.NewGuid()}", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Remove_Existing_RemovesFromList()
    {
        var seller = await CreateAuthorizedClientAsync("fav5s@example.com", "+380501180008");
        var buyer = await CreateAuthorizedClientAsync("fav5b@example.com", "+380501180009");
        var id = await PublishAsync(seller, "Favmark5 коляска");
        await buyer.PutAsync($"/api/me/favorites/{id}", null);

        var response = await buyer.DeleteAsync($"/api/me/favorites/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetFavoritesAsync(buyer)).GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Remove_NotInFavorites_ReturnsNoContent()
    {
        var buyer = await CreateAuthorizedClientAsync("fav6b@example.com", "+380501180010");

        var response = await buyer.DeleteAsync($"/api/me/favorites/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task List_ReturnsNewestAddedFirst()
    {
        var seller = await CreateAuthorizedClientAsync("fav7s@example.com", "+380501180011");
        var buyer = await CreateAuthorizedClientAsync("fav7b@example.com", "+380501180012");
        var first = await PublishAsync(seller, "Favmark7 перше");
        var second = await PublishAsync(seller, "Favmark7 друге");

        await buyer.PutAsync($"/api/me/favorites/{first}", null);
        await buyer.PutAsync($"/api/me/favorites/{second}", null);

        var json = await GetFavoritesAsync(buyer);

        Titles(json).ShouldBe(["Favmark7 друге", "Favmark7 перше"]);
    }

    [Fact]
    public async Task List_Pagination_ReturnsRequestedPage()
    {
        var seller = await CreateAuthorizedClientAsync("fav8s@example.com", "+380501180013");
        var buyer = await CreateAuthorizedClientAsync("fav8b@example.com", "+380501180014");

        foreach (var title in new[] { "Favmark8 а", "Favmark8 б", "Favmark8 в" })
        {
            var id = await PublishAsync(seller, title);
            await buyer.PutAsync($"/api/me/favorites/{id}", null);
        }

        var json = await GetFavoritesAsync(buyer, "page=2&pageSize=2");

        json.GetProperty("total").GetInt32().ShouldBe(3);
        json.GetProperty("page").GetInt32().ShouldBe(2);
        Titles(json).ShouldBe(["Favmark8 а"]);
    }

    [Fact]
    public async Task List_HidesDeactivatedAndShowsAgainAfterActivation()
    {
        var seller = await CreateAuthorizedClientAsync("fav9s@example.com", "+380501180015");
        var buyer = await CreateAuthorizedClientAsync("fav9b@example.com", "+380501180016");
        var id = await PublishAsync(seller, "Favmark9 коляска");
        await buyer.PutAsync($"/api/me/favorites/{id}", null);

        (await seller.PostAsync($"/api/me/listings/{id}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetFavoritesAsync(buyer)).GetProperty("total").GetInt32().ShouldBe(0);

        (await seller.PostAsync($"/api/me/listings/{id}/activate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GetFavoritesAsync(buyer)).GetProperty("total").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task List_IsPrivatePerUser()
    {
        var seller = await CreateAuthorizedClientAsync("fav10s@example.com", "+380501180017");
        var buyer = await CreateAuthorizedClientAsync("fav10b@example.com", "+380501180018");
        var other = await CreateAuthorizedClientAsync("fav10o@example.com", "+380501180019");
        var id = await PublishAsync(seller, "Favmark10 коляска");
        await buyer.PutAsync($"/api/me/favorites/{id}", null);

        (await GetFavoritesAsync(other)).GetProperty("total").GetInt32().ShouldBe(0);
    }
    
        private static async Task<JsonElement> GetJsonAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static bool IsFavoriteOf(JsonElement catalog, Guid listingId) =>
        catalog.GetProperty("items").EnumerateArray()
            .Single(i => i.GetProperty("id").GetGuid() == listingId)
            .GetProperty("isFavorite").GetBoolean();

    [Fact]
    public async Task Catalog_Authorized_MarksOnlyFavorites()
    {
        var seller = await CreateAuthorizedClientAsync("fav11s@example.com", "+380501180020");
        var buyer = await CreateAuthorizedClientAsync("fav11b@example.com", "+380501180021");
        var liked = await PublishAsync(seller, "Favmark11 обране");
        var other = await PublishAsync(seller, "Favmark11 звичайне");
        await buyer.PutAsync($"/api/me/favorites/{liked}", null);

        var json = await GetJsonAsync(buyer, "/api/listings?search=favmark11");

        IsFavoriteOf(json, liked).ShouldBeTrue();
        IsFavoriteOf(json, other).ShouldBeFalse();
    }

    [Fact]
    public async Task Catalog_Guest_IsFavoriteFalse()
    {
        var seller = await CreateAuthorizedClientAsync("fav12s@example.com", "+380501180022");
        var buyer = await CreateAuthorizedClientAsync("fav12b@example.com", "+380501180023");
        var id = await PublishAsync(seller, "Favmark12 коляска");
        await buyer.PutAsync($"/api/me/favorites/{id}", null);

        var json = await GetJsonAsync(factory.CreateClient(), "/api/listings?search=favmark12");

        IsFavoriteOf(json, id).ShouldBeFalse();
    }

    [Fact]
    public async Task Catalog_InvalidToken_IsTreatedAsGuest()
    {
        var seller = await CreateAuthorizedClientAsync("fav13s@example.com", "+380501180024");
        var id = await PublishAsync(seller, "Favmark13 коляска");

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "invalid");

        var json = await GetJsonAsync(client, "/api/listings?search=favmark13");

        IsFavoriteOf(json, id).ShouldBeFalse();
    }

    [Fact]
    public async Task Card_IsFavoritePerUser()
    {
        var seller = await CreateAuthorizedClientAsync("fav14s@example.com", "+380501180025");
        var buyer = await CreateAuthorizedClientAsync("fav14b@example.com", "+380501180026");
        var other = await CreateAuthorizedClientAsync("fav14o@example.com", "+380501180027");
        var id = await PublishAsync(seller, "Favmark14 коляска");
        await buyer.PutAsync($"/api/me/favorites/{id}", null);

        var forBuyer = await GetJsonAsync(buyer, $"/api/listings/{id}");
        var forOther = await GetJsonAsync(other, $"/api/listings/{id}");
        var forGuest = await GetJsonAsync(factory.CreateClient(), $"/api/listings/{id}");

        forBuyer.GetProperty("isFavorite").GetBoolean().ShouldBeTrue();
        forOther.GetProperty("isFavorite").GetBoolean().ShouldBeFalse();
        forGuest.GetProperty("isFavorite").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Similar_MarksFavorites()
    {
        var seller = await CreateAuthorizedClientAsync("fav15s@example.com", "+380501180028");
        var buyer = await CreateAuthorizedClientAsync("fav15b@example.com", "+380501180029");
        var current = await PublishAsync(seller, "Favmark15 поточне");
        var liked = await PublishAsync(seller, "Favmark15 обране");
        var other = await PublishAsync(seller, "Favmark15 звичайне");
        await buyer.PutAsync($"/api/me/favorites/{liked}", null);

        var json = await GetJsonAsync(buyer, $"/api/listings/{current}/similar");

        var items = json.EnumerateArray().ToList();
        items.Single(i => i.GetProperty("id").GetGuid() == liked).GetProperty("isFavorite").GetBoolean().ShouldBeTrue();
        items.Single(i => i.GetProperty("id").GetGuid() == other).GetProperty("isFavorite").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task FavoritesList_ItemsAreMarkedFavorite()
    {
        var seller = await CreateAuthorizedClientAsync("fav16s@example.com", "+380501180030");
        var buyer = await CreateAuthorizedClientAsync("fav16b@example.com", "+380501180031");
        var id = await PublishAsync(seller, "Favmark16 коляска");
        await buyer.PutAsync($"/api/me/favorites/{id}", null);

        var json = await GetFavoritesAsync(buyer);

        json.GetProperty("items")[0].GetProperty("isFavorite").GetBoolean().ShouldBeTrue();
    }
    
        [Fact]
    public async Task Card_FavoritesCount_CountsAllUsersAndDropsAfterRemove()
    {
        var seller = await CreateAuthorizedClientAsync("fav17s@example.com", "+380501180032");
        var buyer1 = await CreateAuthorizedClientAsync("fav17a@example.com", "+380501180033");
        var buyer2 = await CreateAuthorizedClientAsync("fav17b@example.com", "+380501180034");
        var id = await PublishAsync(seller, "Favmark17 коляска");

        var before = await GetJsonAsync(factory.CreateClient(), $"/api/listings/{id}");
        before.GetProperty("favoritesCount").GetInt32().ShouldBe(0);

        await buyer1.PutAsync($"/api/me/favorites/{id}", null);
        await buyer2.PutAsync($"/api/me/favorites/{id}", null);

        var both = await GetJsonAsync(factory.CreateClient(), $"/api/listings/{id}");
        both.GetProperty("favoritesCount").GetInt32().ShouldBe(2);

        await buyer1.DeleteAsync($"/api/me/favorites/{id}");

        var one = await GetJsonAsync(factory.CreateClient(), $"/api/listings/{id}");
        one.GetProperty("favoritesCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task MyListings_ContainsFavoritesCountPerListing()
    {
        var seller = await CreateAuthorizedClientAsync("fav18s@example.com", "+380501180035");
        var buyer1 = await CreateAuthorizedClientAsync("fav18a@example.com", "+380501180036");
        var buyer2 = await CreateAuthorizedClientAsync("fav18b@example.com", "+380501180037");
        var liked = await PublishAsync(seller, "Favmark18 обране");
        var plain = await PublishAsync(seller, "Favmark18 звичайне");
        await buyer1.PutAsync($"/api/me/favorites/{liked}", null);
        await buyer2.PutAsync($"/api/me/favorites/{liked}", null);

        var json = await GetJsonAsync(seller, "/api/me/listings?tab=active");

        var items = json.GetProperty("items").EnumerateArray().ToList();
        items.Single(i => i.GetProperty("id").GetGuid() == liked)
            .GetProperty("favoritesCount").GetInt32().ShouldBe(2);
        items.Single(i => i.GetProperty("id").GetGuid() == plain)
            .GetProperty("favoritesCount").GetInt32().ShouldBe(0);
    }
}