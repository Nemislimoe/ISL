using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class OrderConfirmTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"conf{n}@example.com", $"+380501270{n:000}");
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

    // створює оголошення й замовлення; повертає id замовлення
    private static async Task<Guid> OrderAsync(
        HttpClient seller, HttpClient buyer, string title, string payment, string delivery = "Branch")
    {
        var listing = await PublishAsync(seller, title);

        (await buyer.PutAsync($"/api/me/cart/{listing}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cart = (await (await buyer.GetAsync("/api/me/cart")).Content.ReadFromJsonAsync<JsonElement>())
            .EnumerateArray().ToList();
        var cartId = cart.Single(i => i.GetProperty("listingId").GetGuid() == listing).GetProperty("id").GetGuid();

        var meetup = delivery == "Meetup";
        var response = await buyer.PostAsJsonAsync("/api/orders/checkout", new
        {
            cartItemIds = new[] { cartId },
            deliveryMethod = delivery,
            paymentMethod = payment,
            contactFirstName = "Олена",
            contactLastName = "коваль",
            contactPhone = "+380501270999",
            contactEmail = "olena@example.com",
            city = meetup ? null : "Кривий Ріг",
            details = meetup ? null : "Відділення №5",
            acceptTerms = true
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("id").GetGuid();
    }

    private static async Task<Guid> PaidOrderAsync(HttpClient seller, HttpClient buyer, string title)
    {
        var id = await OrderAsync(seller, buyer, title, "Card");
        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return id;
    }

    // оплачене замовлення, відправлене продавцем
    private static async Task<Guid> ShippedOrderAsync(HttpClient seller, HttpClient buyer, string title)
    {
        var id = await PaidOrderAsync(seller, buyer, title);
        (await seller.PostAsJsonAsync($"/api/me/sales/{id}/ship", new { trackingNumber = "12345678901234" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        return id;
    }

    private static Task<HttpResponseMessage> ConfirmAsync(HttpClient client, Guid id) =>
        client.PostAsync($"/api/orders/{id}/confirm", null);

    private static async Task<JsonElement> OrderDetailsAsync(HttpClient buyer, Guid id) =>
        await (await buyer.GetAsync($"/api/orders/{id}")).Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<string?> ListingStatusAsync(HttpClient seller, Guid listingId)
    {
        var response = await seller.GetAsync($"/api/me/listings/{listingId}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString();
    }

    [Fact]
    public async Task Confirm_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        (await ConfirmAsync(client, Guid.NewGuid())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Confirm_ShippedOrder_SetsDeliveredSoldAndMovesToCompletedTab()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await ShippedOrderAsync(seller, buyer, "Confmark1 коляска");
        var listingId = (await OrderDetailsAsync(buyer, id)).GetProperty("items")[0].GetProperty("listingId").GetGuid();
        (await ListingStatusAsync(seller, listingId)).ShouldBe("Reserved");

        var response = await ConfirmAsync(buyer, id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Delivered");
        json.GetProperty("deliveredAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
        (await ListingStatusAsync(seller, listingId)).ShouldBe("Sold");

        var list = await (await buyer.GetAsync("/api/orders?tab=Completed")).Content.ReadFromJsonAsync<JsonElement>();
        list.GetProperty("total").GetInt32().ShouldBe(1);
        list.GetProperty("counts").GetProperty("completed").GetInt32().ShouldBe(1);
        list.GetProperty("counts").GetProperty("active").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Confirm_InTransitOrder_Works()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await ShippedOrderAsync(seller, buyer, "Confmark2 коляска");
        (await seller.PostAsync($"/api/me/sales/{id}/in-transit", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await OrderDetailsAsync(buyer, id)).GetProperty("status").GetString().ShouldBe("Delivered");
    }

    [Fact]
    public async Task Confirm_CashOnDelivery_MarksPaid()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Confmark3 коляска", "CashOnDelivery");
        (await seller.PostAsJsonAsync($"/api/me/sales/{id}/ship", new { trackingNumber = "12345678901234" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await ConfirmAsync(buyer, id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Delivered");
        json.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        json.GetProperty("paidAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Confirm_PlacedNonMeetupOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Confmark4 коляска");

        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await OrderDetailsAsync(buyer, id)).GetProperty("status").GetString().ShouldBe("Placed");
    }

    [Fact]
    public async Task Confirm_MeetupCashOnDelivery_WorksFromPlaced()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Confmark5 коляска", "CashOnDelivery", "Meetup");

        var response = await ConfirmAsync(buyer, id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Delivered");
        json.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
    }

    [Fact]
    public async Task Confirm_MeetupUnpaidCard_ReturnsConflictUntilPaid()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Confmark6 коляска", "Card", "Meetup");

        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await OrderDetailsAsync(buyer, id)).GetProperty("status").GetString().ShouldBe("Placed");

        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Confirm_Twice_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await ShippedOrderAsync(seller, buyer, "Confmark7 коляска");
        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Confirm_CancelledOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Confmark8 коляска", "CashOnDelivery", "Meetup");
        (await buyer.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "ChangedMind" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await OrderDetailsAsync(buyer, id)).GetProperty("status").GetString().ShouldBe("Cancelled");
    }

    [Fact]
    public async Task Confirm_ForeignSellerOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var id = await ShippedOrderAsync(seller, buyer, "Confmark9 коляска");

        (await ConfirmAsync(other, id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ConfirmAsync(seller, id)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ConfirmAsync(buyer, Guid.NewGuid())).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await OrderDetailsAsync(buyer, id)).GetProperty("status").GetString().ShouldBe("Shipped");
    }

    [Fact]
    public async Task InTransit_AfterConfirm_ReturnsConflictAndKeepsDelivered()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await ShippedOrderAsync(seller, buyer, "Confmark10 коляска");
        (await ConfirmAsync(buyer, id)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await seller.PostAsync($"/api/me/sales/{id}/in-transit", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await OrderDetailsAsync(buyer, id)).GetProperty("status").GetString().ShouldBe("Delivered");
    }

    [Fact]
    public async Task Stats_CountOnlyConfirmedOrders_AndCompletedTabForSeller()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await ShippedOrderAsync(seller, buyer, "Confmark11 перше");
        var second = await ShippedOrderAsync(seller, buyer, "Confmark11 друге");
        await ShippedOrderAsync(seller, buyer, "Confmark11 третє");
        await OrderAsync(seller, buyer, "Confmark11 нове", "CashOnDelivery");

        (await ConfirmAsync(buyer, first)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ConfirmAsync(buyer, second)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var stats = await (await seller.GetAsync("/api/me/sales/stats")).Content.ReadFromJsonAsync<JsonElement>();
        stats.GetProperty("revenue").GetDecimal().ShouldBe(3000);
        stats.GetProperty("soldCount").GetInt32().ShouldBe(2);
        stats.GetProperty("averageCheck").GetDecimal().ShouldBe(1500);
        stats.GetProperty("awaitingShipment").GetInt32().ShouldBe(1);

        var completed = await (await seller.GetAsync("/api/me/sales?tab=Completed")).Content.ReadFromJsonAsync<JsonElement>();
        completed.GetProperty("total").GetInt32().ShouldBe(2);
        completed.GetProperty("counts").GetProperty("active").GetInt32().ShouldBe(2);
    }
}