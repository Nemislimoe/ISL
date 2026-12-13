using ISL.Application.Abstractions;
using ISL.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Testcontainers.PostgreSql;

namespace ISL.Tests;

public class IslApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17")
        .Build();
    private readonly string _storageRoot = Path.Combine(Path.GetTempPath(), "isl-tests-" + Guid.NewGuid().ToString("N"));
    public string StorageRoot => _storageRoot;

    public FakeEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = _db.GetConnectionString(),
                ["Jwt:Key"] = "tests-only-signing-key-at-least-32-characters-long",
                ["Storage:RootPath"] = _storageRoot,
                ["RateLimiting:AuthPermitLimit"] = "100000"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Emails);
        });
    }

    public async Task ExpireVerificationCodesAsync(string email)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var userId = await db.Users
            .Where(u => u.Email == email)
            .Select(u => u.Id)
            .SingleAsync();

        var codes = await db.EmailVerificationCodes
            .Where(c => c.UserId == userId)
            .ToListAsync();

        foreach (var code in codes)
            code.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);

        await db.SaveChangesAsync();
    }
    
    public async Task DeleteAllCategoriesAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM \"Categories\" WHERE \"ParentId\" IS NOT NULL");
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM \"Categories\"");
    }
    
    public async Task InitializeAsync()
    {
        await _db.StartAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_db.GetConnectionString())
            .Options;

        await using var context = new AppDbContext(options);
        await context.Database.MigrateAsync();
    }

    public new async Task DisposeAsync()
    {
        await _db.DisposeAsync();
        if (Directory.Exists(_storageRoot))
            Directory.Delete(_storageRoot, true);
    }
}