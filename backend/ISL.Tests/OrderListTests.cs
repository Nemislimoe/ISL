using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class OrderListTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"ordl{n}@example.com", $"+380501230{n:000}");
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

    private static async Task<Guid> PublishAsync(HttpClient client, string title, decimal price = 1500)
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

    // створює оголошення в продавця й одразу замовлення покупцем; повертає відповідь checkout (одне замовлення)
    private static async Task<JsonElement> OrderAsync(HttpClient seller, HttpClient buyer, string title, string payment = "Card")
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
            contactLastName = "Коваль",
            contactPhone = "+380501230999",
            contactEmail = "olena@example.com",
            city = "Кривий Ріг",
            details = "Відділення №5",
            acceptTerms = true
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<JsonElement>())[0];
    }

    private static async Task<JsonElement> GetListAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"/api/orders?{query}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static List<string?> Titles(JsonElement page) =>
        page.GetProperty("items").EnumerateArray()
            .Select(o => o.GetProperty("items")[0].GetProperty("title").GetString())
            .ToList();

    [Fact]
    public async Task Orders_Get_WithoutToken_ReturnUnauthorized()
    {
        var client = factory.CreateClient();

        (await client.GetAsync("/api/orders")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync($"/api/orders/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_ReturnsNewestFirstWithItemsAndSeller()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Ordlmark1 перше");
        await OrderAsync(seller, buyer, "Ordlmark1 друге");

        var page = await GetListAsync(buyer);

        page.GetProperty("total").GetInt32().ShouldBe(2);
        Titles(page).ShouldBe(["Ordlmark1 друге", "Ordlmark1 перше"]);
        var first = page.GetProperty("items")[0];
        first.GetProperty("status").GetString().ShouldBe("Placed");
        first.GetProperty("total").GetDecimal().ShouldBe(1500);
        first.GetProperty("sellerName").GetString().ShouldBe("Тест Тестовий");
        first.GetProperty("items")[0].GetProperty("imageUrl").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task List_TabsAndCounts_PlacedOrdersAreActive()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Ordlmark2 перше");
        await OrderAsync(seller, buyer, "Ordlmark2 друге");

        var all = await GetListAsync(buyer, "tab=All");
        var active = await GetListAsync(buyer, "tab=Active");
        var completed = await GetListAsync(buyer, "tab=Completed");
        var cancelled = await GetListAsync(buyer, "tab=Cancelled");

        all.GetProperty("total").GetInt32().ShouldBe(2);
        active.GetProperty("total").GetInt32().ShouldBe(2);
        completed.GetProperty("total").GetInt32().ShouldBe(0);
        cancelled.GetProperty("total").GetInt32().ShouldBe(0);

        var counts = all.GetProperty("counts");
        counts.GetProperty("all").GetInt32().ShouldBe(2);
        counts.GetProperty("active").GetInt32().ShouldBe(2);
        counts.GetProperty("completed").GetInt32().ShouldBe(0);
        counts.GetProperty("cancelled").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task List_SearchByTitle_IsCaseInsensitiveAndKeepsCounts()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Ordlmark3 Велосипед");
        await OrderAsync(seller, buyer, "Ordlmark3 Коляска");

        var page = await GetListAsync(buyer, "search=велосипед");

        page.GetProperty("total").GetInt32().ShouldBe(1);
        Titles(page).ShouldBe(["Ordlmark3 Велосипед"]);
        page.GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task List_SearchByNumber_FindsOrder()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Ordlmark4 перше");
        var second = await OrderAsync(seller, buyer, "Ordlmark4 друге");
        var number = second.GetProperty("number").GetInt32();

        var page = await GetListAsync(buyer, $"search={number}");

        page.GetProperty("total").GetInt32().ShouldBe(1);
        Titles(page).ShouldBe(["Ordlmark4 друге"]);
    }

    [Fact]
    public async Task List_Pagination_ReturnsRequestedPage()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        await OrderAsync(seller, buyer, "Ordlmark5 а");
        await OrderAsync(seller, buyer, "Ordlmark5 б");
        await OrderAsync(seller, buyer, "Ordlmark5 в");

        var page = await GetListAsync(buyer, "page=2&pageSize=2");

        page.GetProperty("total").GetInt32().ShouldBe(3);
        page.GetProperty("page").GetInt32().ShouldBe(2);
        Titles(page).ShouldBe(["Ordlmark5 а"]);
    }

    [Fact]
    public async Task List_IsPrivatePerUser()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        await OrderAsync(seller, buyer, "Ordlmark6 коляска");

        var page = await GetListAsync(other);

        page.GetProperty("total").GetInt32().ShouldBe(0);
        page.GetProperty("counts").GetProperty("all").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task List_AfterPay_ShowsPaidStatus()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var order = await OrderAsync(seller, buyer, "Ordlmark7 коляска");
        var id = order.GetProperty("id").GetGuid();

        (await buyer.PostAsync($"/api/orders/{id}/pay", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var page = await GetListAsync(buyer, "tab=Active");
        page.GetProperty("items")[0].GetProperty("paymentStatus").GetString().ShouldBe("Paid");
    }

    [Fact]
    public async Task Details_ReturnsFullOrder()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var order = await OrderAsync(seller, buyer, "Ordlmark8 коляска");
        var id = order.GetProperty("id").GetGuid();

        var response = await buyer.GetAsync($"/api/orders/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("id").GetGuid().ShouldBe(id);
        json.GetProperty("number").GetInt32().ShouldBe(order.GetProperty("number").GetInt32());
        json.GetProperty("deliveryCity").GetString().ShouldBe("Кривий Ріг");
        json.GetProperty("deliveryDetails").GetString().ShouldBe("Відділення №5");
        json.GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Details_ForeignOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var order = await OrderAsync(seller, buyer, "Ordlmark9 коляска");
        var id = order.GetProperty("id").GetGuid();

        (await other.GetAsync($"/api/orders/{id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await buyer.GetAsync($"/api/orders/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}