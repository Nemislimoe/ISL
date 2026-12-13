using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;

namespace ISL.Tests;

public class ReviewTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»

    private static int _counter;

    private async Task<HttpClient> NewUserAsync()
    {
        var n = Interlocked.Increment(ref _counter);
        return await CreateAuthorizedClientAsync($"rev{n}@example.com", $"+380501290{n:000}");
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

    // замовлення з оплатою при отриманні та самовивозом; повертає id замовлення
    private static async Task<Guid> OrderAsync(HttpClient seller, HttpClient buyer, string title)
    {
        var listing = await PublishAsync(seller, title);

        (await buyer.PutAsync($"/api/me/cart/{listing}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var cart = (await (await buyer.GetAsync("/api/me/cart")).Content.ReadFromJsonAsync<JsonElement>())
            .EnumerateArray().ToList();
        var cartId = cart.Single(i => i.GetProperty("listingId").GetGuid() == listing).GetProperty("id").GetGuid();

        var response = await buyer.PostAsJsonAsync("/api/orders/checkout", new
        {
            cartItemIds = new[] { cartId },
            deliveryMethod = "Meetup",
            paymentMethod = "CashOnDelivery",
            contactFirstName = "Олена",
            contactLastName = "Коваль",
            contactPhone = "+380501290999",
            contactEmail = "olena@example.com",
            city = (string?)null,
            details = (string?)null,
            acceptTerms = true
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await response.Content.ReadFromJsonAsync<JsonElement>())[0].GetProperty("id").GetGuid();
    }

    private static async Task<Guid> DeliveredOrderAsync(HttpClient seller, HttpClient buyer, string title)
    {
        var id = await OrderAsync(seller, buyer, title);
        (await buyer.PostAsync($"/api/orders/{id}/confirm", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        return id;
    }

    private static Task<HttpResponseMessage> ReviewAsync(
        HttpClient client, Guid orderId, int rating, string? comment = null) =>
        client.PostAsJsonAsync($"/api/orders/{orderId}/review", new { rating, comment });

    [Fact]
    public async Task Create_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        (await ReviewAsync(client, Guid.NewGuid(), 5)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_DeliveredOrder_ReturnsCreatedWithTrimmedComment()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark1 коляска");

        var response = await ReviewAsync(buyer, id, 5, "  Все чудово  ");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("rating").GetInt32().ShouldBe(5);
        json.GetProperty("comment").GetString().ShouldBe("Все чудово");
    }

    [Fact]
    public async Task Create_BlankComment_SavesNull()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark2 коляска");

        var response = await ReviewAsync(buyer, id, 4, "   ");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("comment").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    public async Task Create_RatingOutOfRange_ReturnsBadRequest(int rating)
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark3 коляска");

        (await ReviewAsync(buyer, id, rating)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_CommentLength_AllowsUpTo1000()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark4 коляска");

        (await ReviewAsync(buyer, id, 5, new string('а', 1001))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReviewAsync(buyer, id, 5, new string('а', 1000))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Create_NotDeliveredOrder_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Revmark5 коляска");

        (await ReviewAsync(buyer, id, 5)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_Twice_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark6 коляска");
        (await ReviewAsync(buyer, id, 5)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await ReviewAsync(buyer, id, 1)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_ForeignSellerOrUnknown_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var other = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark7 коляска");

        (await ReviewAsync(other, id, 5)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReviewAsync(seller, id, 5)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await ReviewAsync(buyer, Guid.NewGuid(), 5)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_DeletedSeller_ReturnsConflict()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark8 коляска");
        (await seller.PostAsJsonAsync("/api/me/delete", new { password = "Test1234" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await ReviewAsync(buyer, id, 5)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }
    
    private static async Task<JsonElement> OrderDetailsAsync(HttpClient buyer, Guid id) =>
        await (await buyer.GetAsync($"/api/orders/{id}")).Content.ReadFromJsonAsync<JsonElement>();

    [Fact]
    public async Task Details_NotDelivered_CannotReview()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await OrderAsync(seller, buyer, "Revmark9 коляска");

        var json = await OrderDetailsAsync(buyer, id);

        json.GetProperty("canReview").GetBoolean().ShouldBeFalse();
        json.GetProperty("review").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Details_Delivered_CanReviewOnlyUntilReviewed()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark10 коляска");
        (await OrderDetailsAsync(buyer, id)).GetProperty("canReview").GetBoolean().ShouldBeTrue();

        (await ReviewAsync(buyer, id, 4, "Добре")).StatusCode.ShouldBe(HttpStatusCode.Created);

        var json = await OrderDetailsAsync(buyer, id);
        json.GetProperty("canReview").GetBoolean().ShouldBeFalse();
        json.GetProperty("review").GetProperty("rating").GetInt32().ShouldBe(4);
        json.GetProperty("review").GetProperty("comment").GetString().ShouldBe("Добре");
    }

    [Fact]
    public async Task Details_DeletedSeller_CannotReview()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark11 коляска");
        (await seller.PostAsJsonAsync("/api/me/delete", new { password = "Test1234" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await OrderDetailsAsync(buyer, id)).GetProperty("canReview").GetBoolean().ShouldBeFalse();
    }
    
        private static async Task<Guid> SellerIdAsync(HttpClient buyer, Guid orderId) =>
        (await OrderDetailsAsync(buyer, orderId)).GetProperty("sellerId").GetGuid();

    private async Task<JsonElement> SellerReviewsAsync(Guid sellerId, string query = "") =>
        await factory.CreateClient().GetFromJsonAsync<JsonElement>($"/api/sellers/{sellerId}/reviews{query}");

    [Fact]
    public async Task List_IsPublicAndShowsAuthorAndItems()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark12 коляска");
        var sellerId = await SellerIdAsync(buyer, id);
        (await SellerReviewsAsync(sellerId)).GetProperty("total").GetInt32().ShouldBe(0);

        (await ReviewAsync(buyer, id, 5, "Супер")).StatusCode.ShouldBe(HttpStatusCode.Created);

        var review = (await SellerReviewsAsync(sellerId)).GetProperty("items")[0];
        review.GetProperty("authorName").GetString().ShouldBe("Тест Т.");
        review.GetProperty("rating").GetInt32().ShouldBe(5);
        review.GetProperty("comment").GetString().ShouldBe("Супер");
        review.GetProperty("items")[0].GetString().ShouldBe("Revmark12 коляска");
    }

    [Fact]
    public async Task List_PaginatesNewestFirst()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var first = await DeliveredOrderAsync(seller, buyer, "Revmark13 перше");
        var second = await DeliveredOrderAsync(seller, buyer, "Revmark13 друге");
        (await ReviewAsync(buyer, first, 3)).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ReviewAsync(buyer, second, 4)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var sellerId = await SellerIdAsync(buyer, first);

        var page1 = await SellerReviewsAsync(sellerId, "?pageSize=1");
        var page2 = await SellerReviewsAsync(sellerId, "?page=2&pageSize=1");

        page1.GetProperty("total").GetInt32().ShouldBe(2);
        page1.GetProperty("items")[0].GetProperty("rating").GetInt32().ShouldBe(4);
        page2.GetProperty("items")[0].GetProperty("rating").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task List_DeletedAuthor_KeepsReviewAnonymized()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark14 коляска");
        var sellerId = await SellerIdAsync(buyer, id);
        (await ReviewAsync(buyer, id, 5)).StatusCode.ShouldBe(HttpStatusCode.Created);

        (await buyer.PostAsJsonAsync("/api/me/delete", new { password = "Test1234" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var json = await SellerReviewsAsync(sellerId);
        json.GetProperty("total").GetInt32().ShouldBe(1);
        json.GetProperty("items")[0].GetProperty("authorName").GetString().ShouldBe("Видалений користувач");
    }

    [Fact]
    public async Task List_UnknownOrDeletedSeller_ReturnsNotFound()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var id = await DeliveredOrderAsync(seller, buyer, "Revmark15 коляска");
        var sellerId = await SellerIdAsync(buyer, id);
        (await seller.PostAsJsonAsync("/api/me/delete", new { password = "Test1234" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var anonymous = factory.CreateClient();

        (await anonymous.GetAsync($"/api/sellers/{sellerId}/reviews"))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await anonymous.GetAsync($"/api/sellers/{Guid.NewGuid()}/reviews"))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
    
    [Fact]
    public async Task Cart_ShowsRoundedSellerRating()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        var listing = await PublishAsync(seller, "Revmark16 у кошику");
        (await buyer.PutAsync($"/api/me/cart/{listing}", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var before = (await buyer.GetFromJsonAsync<JsonElement>("/api/me/cart"))[0];
        before.GetProperty("sellerRating").ValueKind.ShouldBe(JsonValueKind.Null);
        before.GetProperty("sellerReviewsCount").GetInt32().ShouldBe(0);

        foreach (var rating in new[] { 5, 4, 4 })
        {
            var id = await DeliveredOrderAsync(seller, buyer, "Revmark16 коляска");
            (await ReviewAsync(buyer, id, rating)).StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        var after = (await buyer.GetFromJsonAsync<JsonElement>("/api/me/cart"))[0];
        after.GetProperty("sellerRating").GetDouble().ShouldBe(4.3);
        after.GetProperty("sellerReviewsCount").GetInt32().ShouldBe(3);
    }
    
    [Fact]
    public async Task ProfileAndListing_WithoutReviews_ShowNoRating()
    {
        var seller = await NewUserAsync();
        var listing = await PublishAsync(seller, "Revmark17 коляска");
        var anonymous = factory.CreateClient();

        var sellerJson = (await anonymous.GetFromJsonAsync<JsonElement>($"/api/listings/{listing}"))
            .GetProperty("seller");
        var sellerId = sellerJson.GetProperty("id").GetGuid();
        var profile = await anonymous.GetFromJsonAsync<JsonElement>($"/api/users/{sellerId}");

        foreach (var json in new[] { sellerJson, profile })
        {
            json.GetProperty("rating").ValueKind.ShouldBe(JsonValueKind.Null);
            json.GetProperty("reviewsCount").GetInt32().ShouldBe(0);
        }
    }

    [Fact]
    public async Task ProfileAndListing_ShowSellerRating()
    {
        var seller = await NewUserAsync();
        var buyer = await NewUserAsync();
        foreach (var rating in new[] { 5, 4 })
        {
            var id = await DeliveredOrderAsync(seller, buyer, "Revmark18 коляска");
            (await ReviewAsync(buyer, id, rating)).StatusCode.ShouldBe(HttpStatusCode.Created);
        }
        var listing = await PublishAsync(seller, "Revmark18 нова");
        var anonymous = factory.CreateClient();

        var sellerJson = (await anonymous.GetFromJsonAsync<JsonElement>($"/api/listings/{listing}"))
            .GetProperty("seller");
        var sellerId = sellerJson.GetProperty("id").GetGuid();
        var profile = await anonymous.GetFromJsonAsync<JsonElement>($"/api/users/{sellerId}");

        foreach (var json in new[] { sellerJson, profile })
        {
            json.GetProperty("rating").GetDouble().ShouldBe(4.5);
            json.GetProperty("reviewsCount").GetInt32().ShouldBe(2);
        }
    }
}