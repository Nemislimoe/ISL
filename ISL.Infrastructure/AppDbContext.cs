using ISL.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ISL.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Category> Categories => Set<Category>();
}