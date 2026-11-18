using Microsoft.EntityFrameworkCore;

namespace ISL.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options) {
    
}