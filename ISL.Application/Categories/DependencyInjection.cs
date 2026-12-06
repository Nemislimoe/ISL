using ISL.Application.Auth;
using ISL.Application.Categories;
using ISL.Application.Favorites;
using ISL.Application.Listings;
using ISL.Application.Profile;
using ISL.Application.Sellers;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<IListingService, ListingService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IFavoriteService, FavoriteService>();
        services.AddScoped<ISellerService, SellerService>();

        return services;
    }
}