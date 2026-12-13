using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class OrderTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"ord{n}@example.com", $"+380501220{n:000}");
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

    private static async Task<Guid> PublishAsync(HttpClient client, string title, decimal price = 1500,
        bool negotiable = false, bool delivery = true, bool safeDeal = true)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title,
            condition = "Used",
            price = negotiable ? (decimal?)null : price,
            isNegotiable = negotiable,
            city = "Київ",
            deliveryAvailable = delivery,
            safeDealAvailable = safeDeal
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(PngBytes(100)), "file", "a.png");
        (await client.PostAsync($"/api/me/listings/{id}/images", form)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.PostAsync($"/api/me/listings/{id}/publish", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    private static async Task<List<JsonElement>> GetCartAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/me/cart");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
    }

    private static async Task<Guid> AddToCartAsync(HttpClient buyer, Guid listingId)
    {
        (await buyer.PutAsync($"/api/me/cart/{listingId}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var cart = await GetCartAsync(buyer);
        return cart.Single(i => i.GetProperty("listingId").GetGuid() == listingId).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> CheckoutAsync(HttpClient buyer, IEnumerable<Guid> cartItemIds,
        string delivery = "Branch", string payment = "Card", bool acceptTerms = true,
        string? city = "Кривий Ріг", string? details = "Відділення №5") =>
        buyer.PostAsJsonAsync("/api/orders/checkout", new
        {
            cartItemIds,
            deliveryMethod = delivery,
            paymentMethod = payment,
            contactFirstName = "Олена",
            contactLastName = "Коваль",
            contactPhone = "+380501220999",
            contactEmail = "olena@example.com",
            city,
            details,
            acceptTerms
        });

    private static async Task<List<JsonElement>> CheckoutOkAsync(HttpClient buyer, IEnumerable<Guid> cartItemIds,
        string delivery = "Branch", string payment = "Card")
    {
        var response = await CheckoutAsync(buyer, cartItemIds, delivery, payment);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
    }

    private async Task<HttpStatusCode> GetListingStatusAsync(Guid id) =>
        (await factory.CreateClient().GetAsync($"/api/listings/{id}")).StatusCode;

    [Fact]
    public async Task Orders_WithoutToken_ReturnUnauthorized()
    {
        var client = factory.CreateClient();

        (await client.PostAsJsonAsync("/api/orders/checkout", new { })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.PostAsync($"/api/orders/{Guid.NewGuid()}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Checkout_Valid_CreatesOrderReservesAndClearsCart()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark1 коляска");
        var cartId = await AddToCartAsync(buyer, listing);

        var orders = await CheckoutOkAsync(buyer, [cartId]);

        orders.Count.ShouldBe(1);
        var order = orders[0];
        order.GetProperty("status").GetString().ShouldBe("Placed");
        order.GetProperty("paymentStatus").GetString().ShouldBe("Pending");
        order.GetProperty("total").GetDecimal().ShouldBe(1500);
        order.GetProperty("number").GetInt32().ShouldBeGreaterThanOrEqualTo(1000000);
        order.GetProperty("deliveryCity").GetString().ShouldBe("Кривий Ріг");
        var items = order.GetProperty("items").EnumerateArray().ToList();
        items.Count.ShouldBe(1);
        items[0].GetProperty("title").GetString().ShouldBe("Ordmark1 коляска");
        items[0].GetProperty("price").GetDecimal().ShouldBe(1500);

        (await GetCartAsync(buyer)).ShouldBeEmpty();
        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Checkout_SameSellerTwoItems_OneOrderWithSum()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await PublishAsync(seller, "Ordmark2 перше", 1000);
        var second = await PublishAsync(seller, "Ordmark2 друге", 2000);
        var ids = new[] { await AddToCartAsync(buyer, first), await AddToCartAsync(buyer, second) };

        var orders = await CheckoutOkAsync(buyer, ids);

        orders.Count.ShouldBe(1);
        orders[0].GetProperty("total").GetDecimal().ShouldBe(3000);
        orders[0].GetProperty("items").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Checkout_TwoSellers_CreatesTwoOrders()
    {
        var seller1 = await NewUserAsync();
        var seller2 = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await PublishAsync(seller1, "Ordmark3 перше", 1000);
        var second = await PublishAsync(seller2, "Ordmark3 друге", 2000);
        var ids = new[] { await AddToCartAsync(buyer, first), await AddToCartAsync(buyer, second) };

        var orders = await CheckoutOkAsync(buyer, ids);

        orders.Count.ShouldBe(2);
        orders.Select(o => o.GetProperty("total").GetDecimal()).OrderBy(x => x).ShouldBe([1000m, 2000m]);
        orders.Select(o => o.GetProperty("number").GetInt32()).Distinct().Count().ShouldBe(2);
    }

    [Fact]
    public async Task Checkout_OnlySelectedItems_LeavesOthersInCart()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await PublishAsync(seller, "Ordmark4 перше");
        var second = await PublishAsync(seller, "Ordmark4 друге");
        var firstCart = await AddToCartAsync(buyer, first);
        await AddToCartAsync(buyer, second);

        await CheckoutOkAsync(buyer, [firstCart]);

        var cart = await GetCartAsync(buyer);
        cart.Count.ShouldBe(1);
        cart[0].GetProperty("listingId").GetGuid().ShouldBe(second);
    }

    [Fact]
    public async Task Checkout_Meetup_DoesNotNeedAddress()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark5 коляска", delivery: false);
        var cartId = await AddToCartAsync(buyer, listing);

        var response = await CheckoutAsync(buyer, [cartId], delivery: "Meetup", city: null, details: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await response.Content.ReadFromJsonAsync<JsonElement>())[0];
        order.GetProperty("deliveryMethod").GetString().ShouldBe("Meetup");
        order.GetProperty("deliveryCity").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Checkout_WithoutTerms_ReturnsBadRequestAndKeepsCart()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark6 коляска");
        var cartId = await AddToCartAsync(buyer, listing);

        var response = await CheckoutAsync(buyer, [cartId], acceptTerms: false);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetCartAsync(buyer)).Count.ShouldBe(1);
        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Checkout_EmptySelection_ReturnsBadRequest()
    {
        var buyer = await NewUserAsync();

        (await CheckoutAsync(buyer, [])).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Checkout_BranchWithoutAddress_ReturnsBadRequest()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark7 коляска");
        var cartId = await AddToCartAsync(buyer, listing);

        var response = await CheckoutAsync(buyer, [cartId], city: "", details: null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Checkout_NegotiablePrice_ReturnsBadRequest()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark8 договірна", negotiable: true);
        var cartId = await AddToCartAsync(buyer, listing);

        var response = await CheckoutAsync(buyer, [cartId]);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GetListingStatusAsync(listing)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Checkout_DeliveryNotAvailable_BranchRejectedMeetupAllowed()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark9 коляска", delivery: false);
        var cartId = await AddToCartAsync(buyer, listing);

        (await CheckoutAsync(buyer, [cartId], delivery: "Branch")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CheckoutAsync(buyer, [cartId], delivery: "Courier")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CheckoutAsync(buyer, [cartId], delivery: "Meetup", city: null, details: null))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Checkout_SafeDealNotAvailable_SafeDealRejectedOthersAllowed()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark10 коляска", safeDeal: false);
        var cartId = await AddToCartAsync(buyer, listing);

        (await CheckoutAsync(buyer, [cartId], payment: "SafeDeal")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CheckoutAsync(buyer, [cartId], payment: "CashOnDelivery")).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Checkout_ForeignOrUnknownCartItem_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var owner = await NewUserAsync();
        var other = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark11 коляска");
        var ownerCart = await AddToCartAsync(owner, listing);

        (await CheckoutAsync(other, [ownerCart])).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CheckoutAsync(other, [Guid.NewGuid()])).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GetCartAsync(owner)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Checkout_DeactivatedListing_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark12 коляска");
        var cartId = await AddToCartAsync(buyer, listing);
        (await seller.PostAsync($"/api/me/listings/{listing}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await CheckoutAsync(buyer, [cartId]);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetCartAsync(buyer)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Checkout_AllOrNothing_OneUnavailableKeepsOthersUntouched()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await PublishAsync(seller, "Ordmark13 перше");
        var second = await PublishAsync(seller, "Ordmark13 друге");
        var ids = new[] { await AddToCartAsync(buyer, first), await AddToCartAsync(buyer, second) };
        await seller.PostAsync($"/api/me/listings/{second}/deactivate", null);

        var response = await CheckoutAsync(buyer, ids);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GetListingStatusAsync(first)).ShouldBe(HttpStatusCode.OK);
        (await GetCartAsync(buyer)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Checkout_SecondBuyerOfSameListing_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer1 = await NewUserAsync();
        var buyer2 = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark14 коляска");
        var cart1 = await AddToCartAsync(buyer1, listing);
        var cart2 = await AddToCartAsync(buyer2, listing);

        (await CheckoutAsync(buyer1, [cart1])).StatusCode.ShouldBe(HttpStatusCode.Created);
        var second = await CheckoutAsync(buyer2, [cart2]);

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var cart = await GetCartAsync(buyer2);
        cart.Count.ShouldBe(1);
        cart[0].GetProperty("isAvailable").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Reserved_ListingInActiveTab_CannotBeDeactivated()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark15 коляска");
        var cartId = await AddToCartAsync(buyer, listing);
        await CheckoutOkAsync(buyer, [cartId]);

        var active = await seller.GetAsync("/api/me/listings?tab=active");
        active.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = (await active.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray().ToList();
        items.Single(i => i.GetProperty("id").GetGuid() == listing).GetProperty("status").GetString().ShouldBe("Reserved");

        (await seller.PostAsync($"/api/me/listings/{listing}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pay_Card_MarksOrderPaid()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark16 коляска");
        var cartId = await AddToCartAsync(buyer, listing);
        var order = (await CheckoutOkAsync(buyer, [cartId]))[0];

        var response = await buyer.PostAsync($"/api/orders/{order.GetProperty("id").GetGuid()}/pay", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        json.GetProperty("paidAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        json.GetProperty("status").GetString().ShouldBe("Placed");
    }

    [Fact]
    public async Task Pay_Twice_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark17 коляска");
        var cartId = await AddToCartAsync(buyer, listing);
        var id = (await CheckoutOkAsync(buyer, [cartId], payment: "SafeDeal"))[0].GetProperty("id").GetGuid();

        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pay_CashOnDelivery_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark18 коляска");
        var cartId = await AddToCartAsync(buyer, listing);
        var id = (await CheckoutOkAsync(buyer, [cartId], payment: "CashOnDelivery"))[0].GetProperty("id").GetGuid();

        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Pay_ForeignOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var listing = await PublishAsync(seller, "Ordmark19 коляска");
        var cartId = await AddToCartAsync(buyer, listing);
        var id = (await CheckoutOkAsync(buyer, [cartId]))[0].GetProperty("id").GetGuid();

        (await other.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.PostAsync($"/api/orders/{Guid.NewGuid()}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}