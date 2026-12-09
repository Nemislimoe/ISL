using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class OrderCancelTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"ordc{n}@example.com", $"+380501240{n:000}");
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

        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(PngBytes(100)), "file", "a.png");
        (await client.PostAsync($"/api/me/listings/{id}/images", form)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.PostAsync($"/api/me/listings/{id}/publish", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private static async Task<Guid> AddToCartAsync(HttpClient buyer, Guid listingId)
    {
        (await buyer.PutAsync($"/api/me/cart/{listingId}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var cart = (await (await buyer.GetAsync("/api/me/cart")).Content.ReadFromJsonAsync<JsonElement>())
            .EnumerateArray().ToList();
        return cart.Single(i => i.GetProperty("listingId").GetGuid() == listingId).GetProperty("id").GetGuid();
    }

    private static async Task<HttpResponseMessage> CheckoutAsync(HttpClient buyer, Guid cartId, string payment = "Card") =>
        await buyer.PostAsJsonAsync("/api/orders/checkout", new
        {
            cartItemIds = new[] { cartId },
            deliveryMethod = "Branch",
            paymentMethod = payment,
            contactFirstName = "Олена",
            contactLastName = "Коваль",
            contactPhone = "+380501240999",
            contactEmail = "olena@example.com",
            city = "Кривий Ріг",
            details = "Відділення №5",
            acceptTerms = true
        });

    // повертає (id оголошення, id замовлення)
    private static async Task<(Guid Listing, Guid Order)> OrderAsync(HttpClient seller, HttpClient buyer,
        string title, string payment = "Card")
    {
        var listing = await PublishAsync(seller, title);
        var cartId = await AddToCartAsync(buyer, listing);

        var response = await CheckoutAsync(buyer, cartId, payment);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        var order = (await response.Content.ReadFromJsonAsync<JsonElement>())[0];
        return (listing, order.GetProperty("id").GetGuid());
    }

    private static Task<HttpResponseMessage> CancelAsync(HttpClient client, Guid orderId,
        string reason = "ChangedMind", string? comment = null) =>
        client.PostAsJsonAsync($"/api/orders/{orderId}/cancel", new { reason, comment });

    private async Task<HttpStatusCode> GetListingStatusAsync(Guid id) =>
        (await factory.CreateClient().GetAsync($"/api/listings/{id}")).StatusCode;

    [Fact]
    public async Task Cancel_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        (await CancelAsync(client, Guid.NewGuid())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Cancel_Placed_SetsStatusReasonAndReleasesListing()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (listing, order) = await OrderAsync(seller, buyer, "Ordcmark1 коляска");
        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.NotFound);

        var response = await CancelAsync(buyer, order, "FoundCheaper", "  знайшов дешевше  ");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Cancelled");
        json.GetProperty("paymentStatus").GetString().ShouldBe("Pending");
        json.GetProperty("cancelReason").GetString().ShouldBe("FoundCheaper");
        json.GetProperty("cancelComment").GetString().ShouldBe("знайшов дешевше");
        json.GetProperty("cancelledAt").ValueKind.ShouldNotBe(JsonValueKind.Null);

        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cancel_Paid_BecomesRefunded()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (_, order) = await OrderAsync(seller, buyer, "Ordcmark2 коляска");
        (await buyer.PostAsync($"/api/orders/{order}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await CancelAsync(buyer, order, "TooLong");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Cancelled");
        json.GetProperty("paymentStatus").GetString().ShouldBe("Refunded");
        json.GetProperty("cancelComment").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Cancel_CashOnDelivery_StaysPending()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (_, order) = await OrderAsync(seller, buyer, "Ordcmark3 коляска", "CashOnDelivery");

        var response = await CancelAsync(buyer, order);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("paymentStatus").GetString().ShouldBe("Pending");
    }

    [Fact]
    public async Task Cancel_InvalidReason_ReturnsBadRequest()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (listing, order) = await OrderAsync(seller, buyer, "Ordcmark4 коляска");

        (await CancelAsync(buyer, order, "Nonsense")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cancel_TooLongComment_ReturnsBadRequest()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (_, order) = await OrderAsync(seller, buyer, "Ordcmark5 коляска");

        (await CancelAsync(buyer, order, "Other", new string('а', 501))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CancelAsync(buyer, order, "Other", new string('а', 500))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cancel_Twice_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (_, order) = await OrderAsync(seller, buyer, "Ordcmark6 коляска");

        (await CancelAsync(buyer, order)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await CancelAsync(buyer, order)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pay_AfterCancel_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (_, order) = await OrderAsync(seller, buyer, "Ordcmark7 коляска");
        await CancelAsync(buyer, order);

        (await buyer.PostAsync($"/api/orders/{order}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Cancel_ForeignSellerOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var (listing, order) = await OrderAsync(seller, buyer, "Ordcmark8 коляска");

        (await CancelAsync(other, order)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CancelAsync(seller, order)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CancelAsync(buyer, Guid.NewGuid())).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cancel_MovesOrderToCancelledTab()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var (_, order) = await OrderAsync(seller, buyer, "Ordcmark9 коляска");
        await CancelAsync(buyer, order);

        var cancelled = await (await buyer.GetAsync("/api/orders?tab=Cancelled")).Content.ReadFromJsonAsync<JsonElement>();
        var active = await (await buyer.GetAsync("/api/orders?tab=Active")).Content.ReadFromJsonAsync<JsonElement>();

        cancelled.GetProperty("total").GetInt32().ShouldBe(1);
        active.GetProperty("total").GetInt32().ShouldBe(0);
        var counts = active.GetProperty("counts");
        counts.GetProperty("all").GetInt32().ShouldBe(1);
        counts.GetProperty("cancelled").GetInt32().ShouldBe(1);
        counts.GetProperty("active").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Cancel_ListingCanBeOrderedAgainByAnotherBuyer()
    {
        var seller = await NewUserAsync();
        var buyer1 = await NewUserAsync();
        var buyer2 = await NewUserAsync();
        var (listing, order) = await OrderAsync(seller, buyer1, "Ordcmark10 коляска");
        await CancelAsync(buyer1, order);

        var cartId = await AddToCartAsync(buyer2, listing);
        var response = await CheckoutAsync(buyer2, cartId);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }
}