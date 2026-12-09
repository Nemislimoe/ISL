using ISL.Application.Auth;
using ISL.Application.Categories;
using ISL.Application.Favorites;
using ISL.Application.Listings;
using ISL.Application.Profile;
using ISL.Application.Sellers;
using Microsoft.Extensions.DependencyInjection;
using ISL.Application.Addresses;
using ISL.Application.Cart;
using ISL.Application.Orders;
using ISL.Application.Sales;

namespace ISL.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<IListingService, ListingService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IFavoriteService, FavoriteService>();
        services.AddScoped<ISellerService, SellerService>();
        services.AddScoped<IDeliveryAddressService, DeliveryAddressService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<ISalesService, SalesService>();
        services.AddScoped<ISL.Application.Profile.IAccountService, ISL.Application.Profile.AccountService>();

        return services;
    }
}