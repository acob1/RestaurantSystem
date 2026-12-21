using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using Restaurant.Application;

namespace Restaurant.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config, bool development)
    {
        var connection = config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("ConnectionStrings__DefaultConnection is required. See .env.example.");
        var parsed = new NpgsqlConnectionStringBuilder(connection);
        if (!development && parsed.SslMode != SslMode.VerifyFull)
            throw new InvalidOperationException("Hosted databases must use SSL Mode=VerifyFull.");
        parsed.MaxPoolSize = 10; parsed.Timeout = 10; parsed.CommandTimeout = 15;
        services.AddDbContext<BusinessDbContext>(o => o.UseNpgsql(parsed.ConnectionString));

        // Query services
        services.AddScoped<ICatalogQueries, CatalogQueries>();

        // Infrastructure services
        services.AddSingleton<IMediaStorage, CloudinaryStorage>();
        services.TryAddSingleton(TimeProvider.System);

        // Business services
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<IMenuService, MenuService>();
        services.AddScoped<ISettingsService, SettingsService>();
        services.AddScoped<ICartService, CartService>();
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IReceiptService, ReceiptService>();
        services.AddScoped<IMaintenanceService, MaintenanceService>();
        services.AddScoped<ReceiptInbox>();
        services.AddScoped<IAssistantService, AssistantService>();
        services.AddScoped<IEventService, EventService>();
        services.AddScoped<IReportService, ReportService>();
        services.AddHttpClient<NotificationService>(x => x.Timeout = TimeSpan.FromSeconds(60));
        services.AddHttpClient<IPaymentGateway, PaystackGateway>(x => x.Timeout = TimeSpan.FromSeconds(15));
        // Redirects are refused so the WhatsApp access token cannot be carried to another host.
        services.AddHttpClient<IWhatsAppMedia, WhatsAppMedia>(x => x.Timeout = TimeSpan.FromSeconds(20))
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        services.AddScoped<IConversationService, ConversationService>();

        return services;
    }
}
