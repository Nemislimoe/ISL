using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using ISL.Domain.Entities;
using ISL.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Tests;

public class ListingTests(IslApiFactory factory) : IClassFixture<IslApiFactory>
{
    private const int LeafCategoryId = 101; // «Коляски»
    private const int RootCategoryId = 1;   // «Дитячий світ»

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

    [Fact]
    public async Task Create_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_ValidDraft_ReturnsCreatedDraft()
    {
        var client = await CreateAuthorizedClientAsync("listing1@example.com", "+380501160001");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Коляска 2 в 1",
            description = "Стан гарний",
            condition = "Used",
            price = 3000,
            attributes = new Dictionary<string, string> { ["Колір"] = "Сірий" }
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        response.Headers.Location.ShouldNotBeNull();

        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Draft");
        json.GetProperty("condition").GetString().ShouldBe("Used");
        json.GetProperty("price").GetDecimal().ShouldBe(3000m);
        json.GetProperty("attributes").GetProperty("Колір").GetString().ShouldBe("Сірий");
        json.GetProperty("images").GetArrayLength().ShouldBe(0);
        json.GetProperty("publishedAt").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_Negotiable_StoresNullPrice()
    {
        var client = await CreateAuthorizedClientAsync("listing2@example.com", "+380501160002");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Коляска",
            price = 3000,
            isNegotiable = true
        });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("isNegotiable").GetBoolean().ShouldBeTrue();
        json.GetProperty("price").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Create_EmptyCity_TakesCityFromProfile()
    {
        var client = await CreateAuthorizedClientAsync("listing3@example.com", "+380501160003");

        var update = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "Тест",
            lastName = "Тестовий",
            city = "Дніпро",
            about = (string?)null,
            showPhone = false,
            showLastSeen = true
        });
        update.StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("city").GetString().ShouldBe("Дніпро");
    }

    [Fact]
    public async Task Create_ParentCategory_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing4@example.com", "+380501160004");

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = RootCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_UnknownCategory_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing5@example.com", "+380501160005");

        var response = await client.PostAsJsonAsync("/api/me/listings", new { categoryId = 99999 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_NegativePrice_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing6@example.com", "+380501160006");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            price = -5
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_TooLongTitle_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing7@example.com", "+380501160007");

        var response = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = new string('а', 71)
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Get_OwnListing_ReturnsOk()
    {
        var client = await CreateAuthorizedClientAsync("listing8@example.com", "+380501160008");

        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Моя річ"
        });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var response = await client.GetAsync($"/api/me/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("title").GetString().ShouldBe("Моя річ");
    }

    [Fact]
    public async Task Get_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing9@example.com", "+380501160009");
        var other = await CreateAuthorizedClientAsync("listing10@example.com", "+380501160010");

        var created = await owner.PostAsJsonAsync("/api/me/listings", new { categoryId = LeafCategoryId });
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var response = await other.GetAsync($"/api/me/listings/{id}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
    
        private static async Task<Guid> CreateDraftAsync(HttpClient client)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Стара назва",
            price = 1000
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Update_OwnDraft_ReturnsUpdatedListing()
    {
        var client = await CreateAuthorizedClientAsync("listing11@example.com", "+380501160011");
        var id = await CreateDraftAsync(client);

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}", new
        {
            categoryId = LeafCategoryId,
            title = "Нова назва",
            description = "Новий опис",
            condition = "New",
            price = 2500,
            acceptsExchange = true,
            city = "Львів",
            deliveryAvailable = false,
            safeDealAvailable = true
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("title").GetString().ShouldBe("Нова назва");
        json.GetProperty("description").GetString().ShouldBe("Новий опис");
        json.GetProperty("condition").GetString().ShouldBe("New");
        json.GetProperty("price").GetDecimal().ShouldBe(2500m);
        json.GetProperty("acceptsExchange").GetBoolean().ShouldBeTrue();
        json.GetProperty("city").GetString().ShouldBe("Львів");
        json.GetProperty("deliveryAvailable").GetBoolean().ShouldBeFalse();
        json.GetProperty("status").GetString().ShouldBe("Draft");

        var get = await client.GetFromJsonAsync<JsonElement>($"/api/me/listings/{id}");
        get.GetProperty("title").GetString().ShouldBe("Нова назва");
    }

    [Fact]
    public async Task Update_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PutAsJsonAsync($"/api/me/listings/{Guid.NewGuid()}",
            new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Update_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing12@example.com", "+380501160012");
        var other = await CreateAuthorizedClientAsync("listing13@example.com", "+380501160013");
        var id = await CreateDraftAsync(owner);

        var response = await other.PutAsJsonAsync($"/api/me/listings/{id}",
            new { categoryId = LeafCategoryId, title = "Чужа правка" });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_UnknownListing_ReturnsNotFound()
    {
        var client = await CreateAuthorizedClientAsync("listing14@example.com", "+380501160014");

        var response = await client.PutAsJsonAsync($"/api/me/listings/{Guid.NewGuid()}",
            new { categoryId = LeafCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Update_ParentCategory_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing15@example.com", "+380501160015");
        var id = await CreateDraftAsync(client);

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}",
            new { categoryId = RootCategoryId });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Update_SoldListing_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing16@example.com", "+380501160016");
        var id = await CreateDraftAsync(client);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.SingleAsync(l => l.Id == id);
            listing.Status = ListingStatus.Sold;
            await db.SaveChangesAsync();
        }

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}",
            new { categoryId = LeafCategoryId, title = "Спроба зміни" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }
    
        private static byte[] PngBytes(int size)
    {
        var bytes = new byte[size];
        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes, 0);
        return bytes;
    }

    private static MultipartFormDataContent FileContent(byte[] bytes, string fileName)
    {
        var form = new MultipartFormDataContent();
        form.Add(new ByteArrayContent(bytes), "file", fileName);
        return form;
    }

    [Fact]
    public async Task AddImage_ValidPng_ReturnsListingWithImages()
    {
        var client = await CreateAuthorizedClientAsync("listing17@example.com", "+380501160017");
        var id = await CreateDraftAsync(client);

        var first = await client.PostAsync($"/api/me/listings/{id}/images", FileContent(PngBytes(100), "a.png"));
        first.StatusCode.ShouldBe(HttpStatusCode.OK);

        var second = await client.PostAsync($"/api/me/listings/{id}/images", FileContent(PngBytes(100), "b.png"));
        second.StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await second.Content.ReadFromJsonAsync<JsonElement>();
        var images = json.GetProperty("images");
        images.GetArrayLength().ShouldBe(2);
        images[0].GetProperty("sortOrder").GetInt32().ShouldBe(0);
        images[1].GetProperty("sortOrder").GetInt32().ShouldBe(1);

        var url = images[0].GetProperty("url").GetString();
        url.ShouldNotBeNull();
        url.ShouldStartWith("/uploads/listings/");
        url.ShouldEndWith(".png");

        var file = await factory.CreateClient().GetAsync(url);
        file.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AddImage_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync($"/api/me/listings/{Guid.NewGuid()}/images",
            FileContent(PngBytes(100), "a.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task AddImage_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing18@example.com", "+380501160018");
        var other = await CreateAuthorizedClientAsync("listing19@example.com", "+380501160019");
        var id = await CreateDraftAsync(owner);

        var response = await other.PostAsync($"/api/me/listings/{id}/images",
            FileContent(PngBytes(100), "a.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task AddImage_NotAnImage_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing20@example.com", "+380501160020");
        var id = await CreateDraftAsync(client);

        var response = await client.PostAsync($"/api/me/listings/{id}/images",
            FileContent("це просто текст, а не зображення"u8.ToArray(), "a.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AddImage_EleventhImage_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing21@example.com", "+380501160021");
        var id = await CreateDraftAsync(client);

        for (var i = 0; i < 10; i++)
        {
            var ok = await client.PostAsync($"/api/me/listings/{id}/images", FileContent(PngBytes(100), "a.png"));
            ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var response = await client.PostAsync($"/api/me/listings/{id}/images", FileContent(PngBytes(100), "a.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AddImage_TooLarge_ReturnsPayloadTooLarge()
    {
        var client = await CreateAuthorizedClientAsync("listing22@example.com", "+380501160022");
        var id = await CreateDraftAsync(client);

        var response = await client.PostAsync($"/api/me/listings/{id}/images",
            FileContent(PngBytes(10 * 1024 * 1024 + 1), "big.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task AddImage_SoldListing_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing23@example.com", "+380501160023");
        var id = await CreateDraftAsync(client);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.SingleAsync(l => l.Id == id);
            listing.Status = ListingStatus.Sold;
            await db.SaveChangesAsync();
        }

        var response = await client.PostAsync($"/api/me/listings/{id}/images", FileContent(PngBytes(100), "a.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }
    
        private static async Task<JsonElement> UploadPngAsync(HttpClient client, Guid listingId)
    {
        var response = await client.PostAsync($"/api/me/listings/{listingId}/images",
            FileContent(PngBytes(100), "a.png"));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    [Fact]
    public async Task DeleteImage_FirstOfThree_ReordersAndRemovesFile()
    {
        var client = await CreateAuthorizedClientAsync("listing24@example.com", "+380501160024");
        var id = await CreateDraftAsync(client);

        await UploadPngAsync(client, id);
        await UploadPngAsync(client, id);
        var withThree = await UploadPngAsync(client, id);

        var images = withThree.GetProperty("images");
        images.GetArrayLength().ShouldBe(3);
        var removedId = images[0].GetProperty("id").GetGuid();
        var removedUrl = images[0].GetProperty("url").GetString()!;
        var secondId = images[1].GetProperty("id").GetGuid();
        var thirdId = images[2].GetProperty("id").GetGuid();
        var secondUrl = images[1].GetProperty("url").GetString()!;

        var response = await client.DeleteAsync($"/api/me/listings/{id}/images/{removedId}");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        var rest = json.GetProperty("images");
        rest.GetArrayLength().ShouldBe(2);
        rest[0].GetProperty("id").GetGuid().ShouldBe(secondId);
        rest[0].GetProperty("sortOrder").GetInt32().ShouldBe(0);
        rest[1].GetProperty("id").GetGuid().ShouldBe(thirdId);
        rest[1].GetProperty("sortOrder").GetInt32().ShouldBe(1);

        var anonymous = factory.CreateClient();
        (await anonymous.GetAsync(removedUrl)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await anonymous.GetAsync(secondUrl)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task DeleteImage_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.DeleteAsync($"/api/me/listings/{Guid.NewGuid()}/images/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task DeleteImage_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing25@example.com", "+380501160025");
        var other = await CreateAuthorizedClientAsync("listing26@example.com", "+380501160026");
        var id = await CreateDraftAsync(owner);
        var withImage = await UploadPngAsync(owner, id);
        var imageId = withImage.GetProperty("images")[0].GetProperty("id").GetGuid();

        var response = await other.DeleteAsync($"/api/me/listings/{id}/images/{imageId}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteImage_UnknownImage_ReturnsNotFound()
    {
        var client = await CreateAuthorizedClientAsync("listing27@example.com", "+380501160027");
        var id = await CreateDraftAsync(client);

        var response = await client.DeleteAsync($"/api/me/listings/{id}/images/{Guid.NewGuid()}");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task DeleteImage_SoldListing_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing28@example.com", "+380501160028");
        var id = await CreateDraftAsync(client);
        var withImage = await UploadPngAsync(client, id);
        var imageId = withImage.GetProperty("images")[0].GetProperty("id").GetGuid();

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var listing = await db.Listings.SingleAsync(l => l.Id == id);
            listing.Status = ListingStatus.Sold;
            await db.SaveChangesAsync();
        }

        var response = await client.DeleteAsync($"/api/me/listings/{id}/images/{imageId}");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }
    
        private static async Task<Guid> CreateReadyDraftAsync(HttpClient client, bool negotiable = false)
    {
        var created = await client.PostAsJsonAsync("/api/me/listings", new
        {
            categoryId = LeafCategoryId,
            title = "Коляска",
            condition = "Used",
            price = negotiable ? (int?)null : 1500,
            isNegotiable = negotiable,
            city = "Київ"
        });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);

        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        await UploadPngAsync(client, id);

        return id;
    }

    [Fact]
    public async Task Publish_CompleteDraft_ReturnsPublished()
    {
        var client = await CreateAuthorizedClientAsync("listing29@example.com", "+380501160029");
        var id = await CreateReadyDraftAsync(client);

        var response = await client.PostAsync($"/api/me/listings/{id}/publish", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Published");
        json.GetProperty("publishedAt").ValueKind.ShouldNotBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Publish_NegotiableWithoutPrice_ReturnsPublished()
    {
        var client = await CreateAuthorizedClientAsync("listing30@example.com", "+380501160030");
        var id = await CreateReadyDraftAsync(client, negotiable: true);

        var response = await client.PostAsync($"/api/me/listings/{id}/publish", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Published");
        json.GetProperty("price").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Publish_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync($"/api/me/listings/{Guid.NewGuid()}/publish", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Publish_IncompleteDraft_ReturnsBadRequestAndStaysDraft()
    {
        var client = await CreateAuthorizedClientAsync("listing31@example.com", "+380501160031");
        var id = await CreateDraftAsync(client);

        var response = await client.PostAsync($"/api/me/listings/{id}/publish", null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("errors").GetArrayLength().ShouldBeGreaterThan(0);

        var get = await client.GetFromJsonAsync<JsonElement>($"/api/me/listings/{id}");
        get.GetProperty("status").GetString().ShouldBe("Draft");
    }

    [Fact]
    public async Task Publish_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing32@example.com", "+380501160032");
        var other = await CreateAuthorizedClientAsync("listing33@example.com", "+380501160033");
        var id = await CreateReadyDraftAsync(owner);

        var response = await other.PostAsync($"/api/me/listings/{id}/publish", null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Publish_AlreadyPublished_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing34@example.com", "+380501160034");
        var id = await CreateReadyDraftAsync(client);
        (await client.PostAsync($"/api/me/listings/{id}/publish", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await client.PostAsync($"/api/me/listings/{id}/publish", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Update_PublishedToIncomplete_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing35@example.com", "+380501160035");
        var id = await CreateReadyDraftAsync(client);
        (await client.PostAsync($"/api/me/listings/{id}/publish", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await client.PutAsJsonAsync($"/api/me/listings/{id}", new
        {
            categoryId = LeafCategoryId,
            title = "",
            condition = "Used",
            price = 1500,
            city = "Київ"
        });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var get = await client.GetFromJsonAsync<JsonElement>($"/api/me/listings/{id}");
        get.GetProperty("title").GetString().ShouldBe("Коляска");
    }

    [Fact]
    public async Task DeleteImage_LastImageOfPublished_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing36@example.com", "+380501160036");
        var id = await CreateReadyDraftAsync(client);
        var published = await client.PostAsync($"/api/me/listings/{id}/publish", null);
        published.StatusCode.ShouldBe(HttpStatusCode.OK);

        var json = await published.Content.ReadFromJsonAsync<JsonElement>();
        var imageId = json.GetProperty("images")[0].GetProperty("id").GetGuid();

        var response = await client.DeleteAsync($"/api/me/listings/{id}/images/{imageId}");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
    
        private async Task SetStatusAsync(Guid listingId, ListingStatus status)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var listing = await db.Listings.SingleAsync(l => l.Id == listingId);
        listing.Status = status;
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> CreatePublishedAsync(HttpClient client, string title)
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
        await UploadPngAsync(client, id);

        var published = await client.PostAsync($"/api/me/listings/{id}/publish", null);
        published.StatusCode.ShouldBe(HttpStatusCode.OK);

        return id;
    }

    // продавець: 1 опубліковане, 1 чернетка, 1 архівне, 1 продане
    private async Task<HttpClient> CreateSellerWithMixedListingsAsync(string email, string phone)
    {
        var client = await CreateAuthorizedClientAsync(email, phone);

        await CreatePublishedAsync(client, "Коляска");
        await CreateDraftAsync(client);

        var archivedId = await CreateDraftAsync(client);
        await SetStatusAsync(archivedId, ListingStatus.Archived);

        var soldId = await CreateDraftAsync(client);
        await SetStatusAsync(soldId, ListingStatus.Sold);

        return client;
    }

    [Fact]
    public async Task List_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/me/listings");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task List_Default_ReturnsActiveWithCounts()
    {
        var client = await CreateSellerWithMixedListingsAsync("listing37@example.com", "+380501160037");

        var response = await client.GetAsync("/api/me/listings");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("total").GetInt32().ShouldBe(1);
        json.GetProperty("page").GetInt32().ShouldBe(1);

        var items = json.GetProperty("items");
        items.GetArrayLength().ShouldBe(1);
        items[0].GetProperty("status").GetString().ShouldBe("Published");
        items[0].GetProperty("title").GetString().ShouldBe("Коляска");
        items[0].GetProperty("mainImageUrl").GetString()!.ShouldStartWith("/uploads/listings/");

        var counts = json.GetProperty("counts");
        counts.GetProperty("active").GetInt32().ShouldBe(1);
        counts.GetProperty("inactive").GetInt32().ShouldBe(2);
        counts.GetProperty("sold").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task List_InactiveTab_ReturnsDraftsAndArchived()
    {
        var client = await CreateSellerWithMixedListingsAsync("listing38@example.com", "+380501160038");

        var json = await client.GetFromJsonAsync<JsonElement>("/api/me/listings?tab=inactive");

        json.GetProperty("total").GetInt32().ShouldBe(2);
        var statuses = json.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("status").GetString())
            .ToList();
        statuses.ShouldBe(new[] { "Draft", "Archived" }, ignoreOrder: true);
    }

    [Fact]
    public async Task List_SoldTab_ReturnsSoldOnly()
    {
        var client = await CreateSellerWithMixedListingsAsync("listing39@example.com", "+380501160039");

        var json = await client.GetFromJsonAsync<JsonElement>("/api/me/listings?tab=sold");

        json.GetProperty("total").GetInt32().ShouldBe(1);
        json.GetProperty("items")[0].GetProperty("status").GetString().ShouldBe("Sold");
    }

    [Fact]
    public async Task List_Search_IsCaseInsensitiveAndDoesNotAffectCounts()
    {
        var client = await CreateAuthorizedClientAsync("listing40@example.com", "+380501160040");
        await CreatePublishedAsync(client, "Велосипед гірський");
        await CreatePublishedAsync(client, "Шолом");

        var json = await client.GetFromJsonAsync<JsonElement>("/api/me/listings?search=ВЕЛОСИПЕД");

        json.GetProperty("total").GetInt32().ShouldBe(1);
        json.GetProperty("items")[0].GetProperty("title").GetString().ShouldBe("Велосипед гірський");
        json.GetProperty("counts").GetProperty("active").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task List_OtherUser_SeesNothing()
    {
        await CreateSellerWithMixedListingsAsync("listing41@example.com", "+380501160041");
        var other = await CreateAuthorizedClientAsync("listing42@example.com", "+380501160042");

        var json = await other.GetFromJsonAsync<JsonElement>("/api/me/listings");

        json.GetProperty("total").GetInt32().ShouldBe(0);
        json.GetProperty("items").GetArrayLength().ShouldBe(0);
        var counts = json.GetProperty("counts");
        counts.GetProperty("active").GetInt32().ShouldBe(0);
        counts.GetProperty("inactive").GetInt32().ShouldBe(0);
        counts.GetProperty("sold").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task List_Paging_ReturnsRequestedPageAndClampsPageSize()
    {
        var client = await CreateAuthorizedClientAsync("listing43@example.com", "+380501160043");
        await CreateDraftAsync(client);
        await CreateDraftAsync(client);
        await CreateDraftAsync(client);

        var second = await client.GetFromJsonAsync<JsonElement>("/api/me/listings?tab=inactive&page=2&pageSize=2");
        second.GetProperty("total").GetInt32().ShouldBe(3);
        second.GetProperty("items").GetArrayLength().ShouldBe(1);

        var clamped = await client.GetFromJsonAsync<JsonElement>("/api/me/listings?tab=inactive&pageSize=1000");
        clamped.GetProperty("pageSize").GetInt32().ShouldBe(50);
        clamped.GetProperty("items").GetArrayLength().ShouldBe(3);
    }

    [Fact]
    public async Task List_UnknownTab_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing44@example.com", "+380501160044");

        var response = await client.GetAsync("/api/me/listings?tab=unknown");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
    
        [Fact]
    public async Task Deactivate_Published_ReturnsArchivedAndMovesToInactiveTab()
    {
        var client = await CreateAuthorizedClientAsync("listing45@example.com", "+380501160045");
        var id = await CreatePublishedAsync(client, "Коляска");

        var response = await client.PostAsync($"/api/me/listings/{id}/deactivate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Archived");

        var list = await client.GetFromJsonAsync<JsonElement>("/api/me/listings");
        list.GetProperty("counts").GetProperty("active").GetInt32().ShouldBe(0);
        list.GetProperty("counts").GetProperty("inactive").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Deactivate_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync($"/api/me/listings/{Guid.NewGuid()}/deactivate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Deactivate_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing46@example.com", "+380501160046");
        var other = await CreateAuthorizedClientAsync("listing47@example.com", "+380501160047");
        var id = await CreatePublishedAsync(owner, "Коляска");

        var response = await other.PostAsync($"/api/me/listings/{id}/deactivate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Deactivate_Draft_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing48@example.com", "+380501160048");
        var id = await CreateDraftAsync(client);

        var response = await client.PostAsync($"/api/me/listings/{id}/deactivate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Activate_Archived_ReturnsPublishedAndKeepsPublishedAt()
    {
        var client = await CreateAuthorizedClientAsync("listing49@example.com", "+380501160049");
        var id = await CreatePublishedAsync(client, "Коляска");

        var before = await client.GetFromJsonAsync<JsonElement>($"/api/me/listings/{id}");
        var publishedAt = before.GetProperty("publishedAt").GetDateTime();

        (await client.PostAsync($"/api/me/listings/{id}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await client.PostAsync($"/api/me/listings/{id}/activate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("status").GetString().ShouldBe("Published");
        json.GetProperty("publishedAt").GetDateTime().ShouldBe(publishedAt);
    }

    [Fact]
    public async Task Activate_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.PostAsync($"/api/me/listings/{Guid.NewGuid()}/activate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Activate_OtherUsersListing_ReturnsNotFound()
    {
        var owner = await CreateAuthorizedClientAsync("listing50@example.com", "+380501160050");
        var other = await CreateAuthorizedClientAsync("listing51@example.com", "+380501160051");
        var id = await CreatePublishedAsync(owner, "Коляска");
        (await owner.PostAsync($"/api/me/listings/{id}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await other.PostAsync($"/api/me/listings/{id}/activate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Activate_Published_ReturnsConflict()
    {
        var client = await CreateAuthorizedClientAsync("listing52@example.com", "+380501160052");
        var id = await CreatePublishedAsync(client, "Коляска");

        var response = await client.PostAsync($"/api/me/listings/{id}/activate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Activate_IncompleteArchived_ReturnsBadRequest()
    {
        var client = await CreateAuthorizedClientAsync("listing53@example.com", "+380501160053");
        var id = await CreateDraftAsync(client);
        await SetStatusAsync(id, ListingStatus.Archived);

        var response = await client.PostAsync($"/api/me/listings/{id}/activate", null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("errors").GetArrayLength().ShouldBeGreaterThan(0);
    }
    
        private static async Task SetShowPhoneAsync(HttpClient client, bool showPhone)
    {
        var response = await client.PutAsJsonAsync("/api/me", new
        {
            firstName = "Тест",
            lastName = "Тестовий",
            city = "Київ",
            about = (string?)null,
            showPhone,
            showLastSeen = true
        });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task GetPhone_ShowPhoneTrue_ReturnsPhoneToOtherUser()
    {
        var seller = await CreateAuthorizedClientAsync("listing54@example.com", "+380501160054");
        var buyer = await CreateAuthorizedClientAsync("listing55@example.com", "+380501160055");
        await SetShowPhoneAsync(seller, true);
        var id = await CreatePublishedAsync(seller, "Коляска");

        var response = await buyer.GetAsync($"/api/listings/{id}/phone");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        json.GetProperty("phone").GetString().ShouldBe("+380501160054");
    }

    [Fact]
    public async Task GetPhone_ShowPhoneFalse_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("listing56@example.com", "+380501160056");
        var buyer = await CreateAuthorizedClientAsync("listing57@example.com", "+380501160057");
        await SetShowPhoneAsync(seller, false);
        var id = await CreatePublishedAsync(seller, "Коляска");

        var response = await buyer.GetAsync($"/api/listings/{id}/phone");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPhone_WithoutToken_ReturnsUnauthorized()
    {
        var client = factory.CreateClient();

        var response = await client.GetAsync($"/api/listings/{Guid.NewGuid()}/phone");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task GetPhone_DraftListing_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("listing58@example.com", "+380501160058");
        var buyer = await CreateAuthorizedClientAsync("listing59@example.com", "+380501160059");
        await SetShowPhoneAsync(seller, true);
        var id = await CreateDraftAsync(seller);

        var response = await buyer.GetAsync($"/api/listings/{id}/phone");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPhone_DeactivatedListing_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("listing60@example.com", "+380501160060");
        var buyer = await CreateAuthorizedClientAsync("listing61@example.com", "+380501160061");
        await SetShowPhoneAsync(seller, true);
        var id = await CreatePublishedAsync(seller, "Коляска");
        (await seller.PostAsync($"/api/me/listings/{id}/deactivate", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await buyer.GetAsync($"/api/listings/{id}/phone");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPhone_UnknownListing_ReturnsNotFound()
    {
        var client = await CreateAuthorizedClientAsync("listing62@example.com", "+380501160062");

        var response = await client.GetAsync($"/api/listings/{Guid.NewGuid()}/phone");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetPhone_AfterSellerHidesPhone_ReturnsNotFound()
    {
        var seller = await CreateAuthorizedClientAsync("listing63@example.com", "+380501160063");
        var buyer = await CreateAuthorizedClientAsync("listing64@example.com", "+380501160064");
        await SetShowPhoneAsync(seller, true);
        var id = await CreatePublishedAsync(seller, "Коляска");
        (await buyer.GetAsync($"/api/listings/{id}/phone")).StatusCode.ShouldBe(HttpStatusCode.OK);

        await SetShowPhoneAsync(seller, false);

        var response = await buyer.GetAsync($"/api/listings/{id}/phone");
        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}