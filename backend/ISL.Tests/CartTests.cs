using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class CartTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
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

    private static async Task<List<JsonElement>> GetCartAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/me/cart");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
    }

    [Fact]
    public async Task Cart_WithoutToken_ReturnUnauthorized()
    {
        var client = factory.CreateClient();
        var id = Guid.NewGuid();

        (await client.GetAsync("/api/me/cart")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PutAsync($"/api/me/cart/{id}", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.DeleteAsync($"/api/me/cart/{id}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Add_Published_AppearsInCart()
    {
        var seller = await CreateAuthorizedClientAsync("cart1s@example.com", "+380501210001");
        var buyer = await CreateAuthorizedClientAsync("cart1b@example.com", "+380501210002");
        var id = await PublishAsync(seller, "Cartmark1 коляска");

        var response = await buyer.PutAsync($"/api/me/cart/{id}", null);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var cart = await GetCartAsync(buyer);
        cart.Count.ShouldBe(1);
        var item = cart[0];
        item.GetProperty("listingId").GetGuid().ShouldBe(id);
        item.GetProperty("title").GetString().ShouldBe("Cartmark1 коляска");
        item.GetProperty("price").GetDecimal().ShouldBe(1500);
        item.GetProperty("city").GetString().ShouldBe("Київ");
        item.GetProperty("sellerName").GetString().ShouldBe("Тест Тестовий");
        item.GetProperty("isAvailable").GetBoolean().ShouldBeTrue();
        item.GetProperty("imageUrl").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Add_Twice_IsIdempotent()
    {
        var seller = await CreateAuthorizedClientAsync("cart2s@example.com", "+380501210003");
        var buyer = await CreateAuthorizedClientAsync("cart2b@example.com", "+380501210004");
        var id = await PublishAsync(seller, "Cartmark2 коляска");

        (await buyer.PutAsync($"/api/me/cart/{id}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await buyer.PutAsync($"/api/me/cart/{id}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await GetCartAsync(buyer)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Add_OwnListing_ReturnsBadRequest()
    {
        var seller = await CreateAuthorizedClientAsync("cart3s@example.com", "+380501210005");
        var id = await PublishAsync(seller, "Cartmark3 власне");

        var response = await seller.PutAsync($"/api/me/cart/{id}", null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetCartAsync(seller)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Add_DraftOrUnknown_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("cart4s@example.com", "+380501210006");
        var buyer = await CreateAuthorizedClientAsync("cart4b@example.com", "+380501210007");
        var draftId = await CreateDraftAsync(seller, "Cartmark4 чернетка");

        (await buyer.PutAsync($"/api/me/cart/{draftId}", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.PutAsync($"/api/me/cart/{Guid.NewGuid()}", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Remove_Existing_RemovesFromCart()
    {
        var seller = await CreateAuthorizedClientAsync("cart5s@example.com", "+380501210008");
        var buyer = await CreateAuthorizedClientAsync("cart5b@example.com", "+380501210009");
        var id = await PublishAsync(seller, "Cartmark5 коляска");
        await buyer.PutAsync($"/api/me/cart/{id}", null);

        var response = await buyer.DeleteAsync($"/api/me/cart/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await GetCartAsync(buyer)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Remove_NotInCart_ReturnsNoContent()
    {
        var buyer = await CreateAuthorizedClientAsync("cart6b@example.com", "+380501210010");

        var response = await buyer.DeleteAsync($"/api/me/cart/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task List_ReturnsNewestAddedFirst()
    {
        var seller = await CreateAuthorizedClientAsync("cart7s@example.com", "+380501210011");
        var buyer = await CreateAuthorizedClientAsync("cart7b@example.com", "+380501210012");
        var first = await PublishAsync(seller, "Cartmark7 перше");
        var second = await PublishAsync(seller, "Cartmark7 друге");

        await buyer.PutAsync($"/api/me/cart/{first}", null);
        await buyer.PutAsync($"/api/me/cart/{second}", null);

        var cart = await GetCartAsync(buyer);

        cart.Select(i => i.GetProperty("title").GetString())
            .ShouldBe(["Cartmark7 друге", "Cartmark7 перше"]);
    }

    [Fact]
    public async Task List_DeactivatedListing_StaysWithIsAvailableFalse()
    {
        var seller = await CreateAuthorizedClientAsync("cart8s@example.com", "+380501210013");
        var buyer = await CreateAuthorizedClientAsync("cart8b@example.com", "+380501210014");
        var id = await PublishAsync(seller, "Cartmark8 коляска");
        await buyer.PutAsync($"/api/me/cart/{id}", null);

        (await seller.PostAsync($"/api/me/listings/{id}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var cart = await GetCartAsync(buyer);
        cart.Count.ShouldBe(1);
        cart[0].GetProperty("isAvailable").GetBoolean().ShouldBeFalse();

        (await seller.PostAsync($"/api/me/listings/{id}/activate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await GetCartAsync(buyer))[0].GetProperty("isAvailable").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task List_IsPrivatePerUser()
    {
        var seller = await CreateAuthorizedClientAsync("cart9s@example.com", "+380501210015");
        var buyer = await CreateAuthorizedClientAsync("cart9b@example.com", "+380501210016");
        var other = await CreateAuthorizedClientAsync("cart9o@example.com", "+380501210017");
        var id = await PublishAsync(seller, "Cartmark9 коляска");
        await buyer.PutAsync($"/api/me/cart/{id}", null);

        (await GetCartAsync(other)).ShouldBeEmpty();
    }
}