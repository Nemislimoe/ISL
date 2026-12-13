using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class SalesTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"sale{n}@example.com", $"+380501250{n:000}");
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
    private static async Task<Guid> OrderAsync(HttpClient seller, HttpClient buyer, string title, string payment)
    {
        var listing = await PublishAsync(seller, title);

        (await buyer.PutAsync($"/api/me/cart/{listing}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cart = (await (await buyer.GetAsync("/api/me/cart")).Content.ReadFromJsonAsync<JsonElement>())
            .EnumerateArray().ToList();
        var cartId = cart.Single(i => i.GetProperty("listingId").GetGuid() == listing).GetProperty("id").GetGuid();

        var response = await buyer.PostAsJsonAsync("/api/orders/checkout", new
        {
            cartItemIds = new[] { cartId },
            deliveryMethod = "Branch",
            paymentMethod = payment,
            contactFirstName = "Олена",
            contactLastName = "коваль",
            contactPhone = "+380501250999",
            contactEmail = "olena@example.com",
            city = "Кривий Ріг",
            details = "Відділення №5",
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

    private static async Task<JsonElement> GetListAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"/api/me/sales?{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<string?> Titles(JsonElement page) =>
        page.GetProperty("items").EnumerateArray()
            .Select(o => o.GetProperty("items")[0].GetProperty("title").GetString())
            .ToList();

    [Fact]
    public async Task Sales_WithoutToken_ReturnUnauthorized()
    {
        var client = factory.CreateClient();

        (await client.GetAsync("/api/me/sales")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync($"/api/me/sales/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_UnpaidCardOrder_IsHiddenFromSeller()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark1 Card", "Card");
        await OrderAsync(seller, buyer, "Salemark1 Safe", "SafeDeal");

        var page = await GetListAsync(seller);

        page.GetProperty("total").GetInt32().ShouldBe(0);
        page.GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task List_PaidCardOrder_BecomesVisible()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await PaidOrderAsync(seller, buyer, "Salemark2 коляска");

        var page = await GetListAsync(seller);

        page.GetProperty("total").GetInt32().ShouldBe(1);
        page.GetProperty("counts").GetProperty("active").GetInt32().ShouldBe(1);
        var item = page.GetProperty("items")[0];
        item.GetProperty("status").GetString().ShouldBe("Placed");
        item.GetProperty("paymentStatus").GetString().ShouldBe("Paid");
        item.GetProperty("total").GetDecimal().ShouldBe(1500);
    }

    [Fact]
    public async Task List_CashOnDelivery_IsVisibleWithoutPayment()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark3 коляска", "CashOnDelivery");

        var page = await GetListAsync(seller);

        page.GetProperty("total").GetInt32().ShouldBe(1);
        page.GetProperty("items")[0].GetProperty("paymentStatus").GetString().ShouldBe("Pending");
    }

    [Fact]
    public async Task List_ShowsBuyerAsShortName()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark4 коляска", "CashOnDelivery");

        var page = await GetListAsync(seller);

        page.GetProperty("items")[0].GetProperty("buyerName").GetString().ShouldBe("Олена К.");
    }

    [Fact]
    public async Task List_ReturnsNewestFirstAndSearchWorks()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark5 Велосипед", "CashOnDelivery");
        await OrderAsync(seller, buyer, "Salemark5 Коляска", "CashOnDelivery");

        var all = await GetListAsync(seller);
        Titles(all).ShouldBe(["Salemark5 Коляска", "Salemark5 Велосипед"]);

        var found = await GetListAsync(seller, "search=велосипед");
        found.GetProperty("total").GetInt32().ShouldBe(1);
        found.GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task List_SearchByNumber_FindsOrder()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark6 перше", "CashOnDelivery");
        var second = await OrderAsync(seller, buyer, "Salemark6 друге", "CashOnDelivery");

        var details = await (await seller.GetAsync($"/api/me/sales/{second}")).Content.ReadFromJsonAsync<JsonElement>();
        var number = details.GetProperty("number").GetInt32();

        var page = await GetListAsync(seller, $"search={number}");

        page.GetProperty("total").GetInt32().ShouldBe(1);
        Titles(page).ShouldBe(["Salemark6 друге"]);
    }

    [Fact]
    public async Task List_Pagination_ReturnsRequestedPage()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark7 а", "CashOnDelivery");
        await OrderAsync(seller, buyer, "Salemark7 б", "CashOnDelivery");
        await OrderAsync(seller, buyer, "Salemark7 в", "CashOnDelivery");

        var page = await GetListAsync(seller, "page=2&pageSize=2");

        page.GetProperty("total").GetInt32().ShouldBe(3);
        Titles(page).ShouldBe(["Salemark7 а"]);
    }

    [Fact]
    public async Task List_IsPrivatePerSeller_BuyerSeesNothing()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Salemark8 коляска", "CashOnDelivery");

        (await GetListAsync(buyer)).GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task List_CancelledPaidOrder_ShowsInCancelledTabAsRefunded()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await PaidOrderAsync(seller, buyer, "Salemark9 коляска");
        (await buyer.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "ChangedMind" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        var cancelled = await GetListAsync(seller, "tab=Cancelled");
        var active = await GetListAsync(seller, "tab=Active");

        cancelled.GetProperty("total").GetInt32().ShouldBe(1);
        cancelled.GetProperty("items")[0].GetProperty("paymentStatus").GetString().ShouldBe("Refunded");
        active.GetProperty("total").GetInt32().ShouldBe(0);
        active.GetProperty("counts").GetProperty("cancelled").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task List_CancelledUnpaidCardOrder_StaysHidden()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Salemark10 коляска", "Card");
        await buyer.PostAsJsonAsync($"/api/orders/{id}/cancel", new { reason = "ChangedMind" });

        (await GetListAsync(seller)).GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Details_ReturnsFullBuyerDataFromSnapshot()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Salemark11 коляска", "CashOnDelivery");

        var response = await seller.GetAsync($"/api/me/sales/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("buyerFirstName").GetString().ShouldBe("Олена");
        json.GetProperty("buyerLastName").GetString().ShouldBe("коваль");
        json.GetProperty("buyerPhone").GetString().ShouldBe("+380501250999");
        json.GetProperty("buyerEmail").GetString().ShouldBe("olena@example.com");
        json.GetProperty("deliveryCity").GetString().ShouldBe("Кривий Ріг");
        json.GetProperty("deliveryDetails").GetString().ShouldBe("Відділення №5");
        json.GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Details_UnpaidCardOrder_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Salemark12 коляска", "Card");

        (await seller.GetAsync($"/api/me/sales/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await seller.GetAsync($"/api/me/sales/{id}")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Details_ForeignOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Salemark13 коляска", "CashOnDelivery");

        (await other.GetAsync($"/api/me/sales/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.GetAsync($"/api/me/sales/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await seller.GetAsync($"/api/me/sales/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}