using ISL.Application.Addresses;
using ISL.Application.Auth;
using ISL.Application.Cart;
using ISL.Application.Categories;
using ISL.Application.Favorites;
using ISL.Application.Listings;
using ISL.Application.Orders;
using ISL.Application.Profile;
using ISL.Application.Reviews;
using ISL.Application.Sales;
using ISL.Application.Sellers;
using Microsoft.Extensions.DependencyInjection;

namespace ISL.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<ISL.Application.Auth.PasswordResetService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<IListingService, ListingService>();
        services.AddScoped<ICatalogService, CatalogService>();
        services.AddScoped<IFavoriteService, FavoriteService>();
        services.AddScoped<ISellerService, SellerService>();
        services.AddScoped<IDeliveryAddressService, DeliveryAddressService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<ISalesService, SalesService>();
        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IReviewService, ReviewService>();

        return services;
    }
}