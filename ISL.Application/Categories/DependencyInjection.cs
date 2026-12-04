using ISL.Application.Auth;
using ISL.Application.Categories;
using ISL.Application.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IProfileService, ProfileService>();

        return services;
    }
}