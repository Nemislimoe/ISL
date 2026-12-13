using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class SalesShipTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"ship{n}@example.com", $"+380501260{n:000}");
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
            contactPhone = "+380501260999",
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

    private static Task<HttpResponseMessage> ShipAsync(HttpClient client, Guid id, string? trackingNumber) =>
        client.PostAsJsonAsync($"/api/me/sales/{id}/ship", new { trackingNumber });

    private static async Task<JsonElement> DetailsAsync(HttpClient client, Guid id) =>
        await (await client.GetAsync($"/api/me/sales/{id}")).Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Ship_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        (await ShipAsync(client, Guid.NewGuid(), "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ship_PaidOrder_SetsShippedAndNormalizedTrackingNumber()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark1 коляска");

        var response = await ShipAsync(seller, id, " ab12345678 ");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Shipped");
        json.GetProperty("trackingNumber").GetString().ShouldBe("AB12345678");
        json.GetProperty("shippedAt").ValueKind.ShouldNotBe(JsonValueKind.Null);

        var details = await DetailsAsync(seller, id);
        details.GetProperty("status").GetString().ShouldBe("Shipped");
        details.GetProperty("trackingNumber").GetString().ShouldBe("AB12345678");
    }

    [Fact]
    public async Task Ship_CashOnDeliveryWithoutPayment_Works()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Shipmark2 коляска", "CashOnDelivery");

        (await ShipAsync(seller, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await DetailsAsync(seller, id)).GetProperty("status").GetString().ShouldBe("Shipped");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1234567")]
    [InlineData("ABC-12345678")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ12345")]
    public async Task Ship_InvalidTrackingNumber_ReturnsBadRequest(string? trackingNumber)
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark3 коляска");

        (await ShipAsync(seller, id, trackingNumber)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await DetailsAsync(seller, id)).GetProperty("status").GetString().ShouldBe("Placed");
    }

    [Fact]
    public async Task Ship_Twice_ReturnsConflictAndKeepsFirstNumber()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark4 коляска");
        (await ShipAsync(seller, id, "11111111")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ShipAsync(seller, id, "22222222")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await DetailsAsync(seller, id)).GetProperty("trackingNumber").GetString().ShouldBe("11111111");
    }

    [Fact]
    public async Task Ship_UnpaidCardOrder_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Shipmark5 коляска", "Card");

        (await ShipAsync(seller, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ship_ForeignOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Shipmark6 коляска", "CashOnDelivery");

        (await ShipAsync(other, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ShipAsync(buyer, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ShipAsync(seller, Guid.NewGuid(), "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ship_CancelledOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark7 коляска");
        (await buyer.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "ChangedMind" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        (await ShipAsync(seller, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Ship_MeetupOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Shipmark8 коляска", "CashOnDelivery", "Meetup");

        (await ShipAsync(seller, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await DetailsAsync(seller, id)).GetProperty("status").GetString().ShouldBe("Placed");
    }
    
        private static Task<HttpResponseMessage> InTransitAsync(HttpClient client, Guid id) =>
        client.PostAsync($"/api/me/sales/{id}/in-transit", null);

    [Fact]
    public async Task InTransit_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        (await InTransitAsync(client, Guid.NewGuid())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task InTransit_ShippedOrder_SetsInTransitAndKeepsTrackingNumber()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark9 коляска");
        (await ShipAsync(seller, id, "12345678901234")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await InTransitAsync(seller, id);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("InTransit");
        json.GetProperty("trackingNumber").GetString().ShouldBe("12345678901234");
        json.GetProperty("inTransitAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task InTransit_PlacedOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark10 коляска");

        (await InTransitAsync(seller, id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await DetailsAsync(seller, id)).GetProperty("status").GetString().ShouldBe("Placed");
    }

    [Fact]
    public async Task InTransit_Twice_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Shipmark11 коляска");
        await ShipAsync(seller, id, "12345678901234");
        (await InTransitAsync(seller, id)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await InTransitAsync(seller, id)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task InTransit_ForeignUnknownOrUnpaid_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var paid = await PaidOrderAsync(seller, buyer, "Shipmark12 коляска");
        var unpaid = await OrderAsync(seller, buyer, "Shipmark12 неоплачена", "Card");
        await ShipAsync(seller, paid, "12345678901234");

        (await InTransitAsync(other, paid)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await InTransitAsync(buyer, paid)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await InTransitAsync(seller, Guid.NewGuid())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await InTransitAsync(seller, unpaid)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Stats_AwaitingShipment_DropsAfterShip_AndOrderStaysActive()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await PaidOrderAsync(seller, buyer, "Shipmark13 перше");
        await OrderAsync(seller, buyer, "Shipmark13 друге", "CashOnDelivery");
        await OrderAsync(seller, buyer, "Shipmark13 неоплачене", "Card");

        async Task<int> AwaitingAsync() =>
            (await (await seller.GetAsync("/api/me/sales/stats")).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("awaitingShipment").GetInt32();

        (await AwaitingAsync()).ShouldBe(2);

        await ShipAsync(seller, first, "12345678901234");
        (await AwaitingAsync()).ShouldBe(1);

        await InTransitAsync(seller, first);
        (await AwaitingAsync()).ShouldBe(1);

        var active = await (await seller.GetAsync("/api/me/sales?tab=Active")).Content.ReadFromJsonAsync<JsonElement>();
        active.GetProperty("total").GetInt32().ShouldBe(2);
    }
}