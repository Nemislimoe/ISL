using ISL.Application.Auth;
using ISL.Application.Categories;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IAuthService, AuthService>();

        return services;
    }
}