using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class AccountDeleteTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101;

    private static int _counter;

    private record TestUser(HttpClient Client, string Email, string Phone);

    private async Task<TestUser> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        var email = $"del{n}@example.com";
        var phone = $"+380501280{n:000}";

        return new TestUser(await CreateAuthorizedClientAsync(email, phone), email, phone);
    }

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

        var login = await LoginAsync(client, email);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", json.GetProperty("accessToken").GetString());

        return client;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email) =>
        client.PostAsJsonAsync("/api/auth/login", new { login = email, password = "Test1234", rememberMe = false });

    private static async Task<Guid> PublishAsync(HttpClient client, string title)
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

        var bytes = new byte[100];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);

        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", "a.png");
        (await client.PostAsync($"/api/me/listings/{id}/images", form)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.PostAsync($"/api/me/listings/{id}/publish", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private static async Task<Guid> OrderAsync(HttpClient buyer, Guid listingId, string payment)
    {
        (await buyer.PutAsync($"/api/me/cart/{listingId}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cartId = (await CartItemAsync(buyer, listingId)).GetProperty("id").GetGuid();

        var response = await buyer.PostAsJsonAsync("/api/orders/checkout", new
        {
            cartItemIds = new[] { cartId },
            deliveryMethod = "Meetup",
            paymentMethod = payment,
            contactFirstName = "Олена",
            contactLastName = "Коваль",
            contactPhone = "+380501280999",
            contactEmail = "olena@example.com",
            acceptTerms = true
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> CartItemAsync(HttpClient buyer, Guid listingId) =>
        (await (await buyer.GetAsync("/api/me/cart")).Content.ReadFromJsonAsync<JsonElement>())
            .EnumerateArray()
            .Single(i => i.GetProperty("listingId").GetGuid() == listingId);

    private static async Task<JsonElement> OrderDetailsAsync(HttpClient buyer, Guid id) =>
        await (await buyer.GetAsync($"/api/orders/{id}")).Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> ListingStatusAsync(HttpClient seller, Guid listingId) =>
        (await (await seller.GetAsync($"/api/me/listings/{listingId}")).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("status").GetString();

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string? password = "Test1234") =>
        client.PostAsJsonAsync("/api/me/delete", new { password });

    [Fact]
    public async Task Delete_WithoutToken_ReturnsUnauthorized()
    {
        (await DeleteAsync(factory.CreateClient())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Delete_WrongOrEmptyPassword_ReturnsBadRequest()
    {
        var user = await NewUserAsync();

        (await DeleteAsync(user.Client, "Wrong1234")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await DeleteAsync(user.Client, null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await user.Client.GetAsync("/api/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Delete_Success_BlocksAccessAndFreesEmailAndPhone()
    {
        var user = await NewUserAsync();
        var me = await (await user.Client.GetAsync("/api/me")).Content.ReadFromJsonAsync<JsonElement>();
        var userId = me.GetProperty("id").GetGuid();

        (await DeleteAsync(user.Client)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var anonymous = factory.CreateClient();
        (await user.Client.GetAsync("/api/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(anonymous, user.Email)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await anonymous.GetAsync($"/api/users/{userId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await anonymous.GetAsync($"/api/users/{userId}/listings")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await CreateAuthorizedClientAsync(user.Email, user.Phone);
    }

    [Fact]
    public async Task Delete_Seller_MakesCartItemUnavailable()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller.Client, "Delmark1 коляска");
        (await buyer.Client.PutAsync($"/api/me/cart/{listing}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await DeleteAsync(seller.Client)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await CartItemAsync(buyer.Client, listing)).GetProperty("isAvailable").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Delete_BuyerWithActiveOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller.Client, "Delmark2 коляска");
        await OrderAsync(buyer.Client, listing, "CashOnDelivery");

        (await DeleteAsync(buyer.Client)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Delete_SellerWithActiveOrder_RollsBackEverything()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var published = await PublishAsync(seller.Client, "Delmark3 вільна");
        var unpaid = await OrderAsync(buyer.Client, await PublishAsync(seller.Client, "Delmark3 неоплачена"), "Card");
        await OrderAsync(buyer.Client, await PublishAsync(seller.Client, "Delmark3 післяплата"), "CashOnDelivery");

        (await DeleteAsync(seller.Client)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await ListingStatusAsync(seller.Client, published)).ShouldBe("Published");
        (await OrderDetailsAsync(buyer.Client, unpaid)).GetProperty("status").GetString().ShouldBe("Placed");
    }

    [Fact]
    public async Task Delete_SellerWithUnpaidCardOrder_CancelsIt()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var order = await OrderAsync(buyer.Client, await PublishAsync(seller.Client, "Delmark4 коляска"), "Card");

        (await DeleteAsync(seller.Client)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var json = await OrderDetailsAsync(buyer.Client, order);
        json.GetProperty("status").GetString().ShouldBe("Cancelled");
        json.GetProperty("cancelReason").GetString().ShouldBe("SellerDeleted");
        (await buyer.Client.PostAsync($"/api/orders/{order}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Delete_SellerWithCompletedOrder_KeepsBuyerHistory()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var order = await OrderAsync(buyer.Client, await PublishAsync(seller.Client, "Delmark5 коляска"), "CashOnDelivery");
        (await buyer.Client.PostAsync($"/api/orders/{order}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await DeleteAsync(seller.Client)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var json = await OrderDetailsAsync(buyer.Client, order);
        json.GetProperty("status").GetString().ShouldBe("Delivered");
        json.GetProperty("sellerName").GetString().ShouldBe("Видалений користувач");
    }

    [Fact]
    public async Task Cancel_WithSellerDeletedReason_ReturnsBadRequest()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var order = await OrderAsync(buyer.Client, await PublishAsync(seller.Client, "Delmark6 коляска"), "CashOnDelivery");

        (await buyer.Client.PostAsJsonAsync($"/api/orders/{order}/cancel", new { reason = "SellerDeleted" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}