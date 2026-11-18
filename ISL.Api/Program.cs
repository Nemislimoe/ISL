using ISL.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Підключення до бази даних (PostgreSQL)
builder.Services.AddInfrastructure(builder.Configuration);

// Контролери та документація API
builder.Services.AddControllers();
builder.Services.AddOpenApi();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();