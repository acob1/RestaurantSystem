using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Restaurant.Application;
using Restaurant.Infrastructure;
using Restaurant.API;
using Restaurant.API.Endpoints;
using Restaurant.API.Security;

var builder = WebApplication.CreateBuilder(args);
if (int.TryParse(Environment.GetEnvironmentVariable("PORT"), out var port)) builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
if (builder.Configuration.GetValue<bool>("Payments:AllowLivePayments") ||
    !string.Equals(builder.Configuration["Paystack:Mode"] ?? "Test", "Test", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException("This milestone only supports test payments.");
if (builder.Configuration["Paystack:SecretKey"]?.StartsWith("sk_live_", StringComparison.Ordinal) == true)
    throw new InvalidOperationException("A live Paystack key is configured. This system only supports test payments.");
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ErrorHandler>();
builder.Services.AddValidation();
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentActor, HttpActor>();
builder.Services.AddAuthentication(RestaurantAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, RestaurantAuthenticationHandler>(RestaurantAuthenticationHandler.SchemeName, null);
builder.Services.AddAuthorization(Policies.Configure);
if (builder.Configuration.GetValue<bool>("Proxy:TrustForwardedHeaders"))
    builder.Services.Configure<ForwardedHeadersOptions>(o => {
        // Only for hosts such as Render where every request arrives through the platform proxy.
        o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        o.KnownIPNetworks.Clear(); o.KnownProxies.Clear(); o.ForwardLimit = 1;
    });
builder.Services.AddHttpClient("meta-test-bridge", client => client.Timeout = TimeSpan.FromSeconds(65));
builder.Services.AddHostedService<MetaTestDispatchWorker>();
builder.Services.AddSingleton<MaintenanceSignal>();
builder.Services.AddHostedService<MaintenanceWorker>();
builder.Services.AddInfrastructure(builder.Configuration, builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing"));
var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).WithHeaders("Authorization", "Content-Type")
    .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE")));
builder.Services.AddRateLimiter(o => RateLimits.Configure(o, builder.Configuration));
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("postgresql", tags: ["ready"]);
var app = builder.Build();
if (app.Configuration.GetValue<bool>("Proxy:TrustForwardedHeaders")) app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.Use(async (ctx, next) => {
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    await next(ctx);
    // Any change may have saved news to announce. Waking the worker here keeps every endpoint free of that concern.
    if (!HttpMethods.IsGet(ctx.Request.Method) && ctx.Response.StatusCode < 300) ctx.RequestServices.GetRequiredService<MaintenanceSignal>().Wake();
});
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = x => x.Tags.Contains("ready") }).AllowAnonymous();
if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
var api = app.MapGroup("/api/v1");
api.MapStaff();
api.MapCustomers();
api.MapOrders();
api.MapPayments();
api.MapMetaWebhook();
api.MapPaystackWebhook();
api.MapCatalog();
api.MapOperations();
if (args.Contains("--create-owner")) {
    // One-shot bootstrap: the password comes from the environment and is never logged or defaulted.
    using var scope = app.Services.CreateScope();
    var staff = scope.ServiceProvider.GetRequiredService<IStaffService>();
    string Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value
        : throw new InvalidOperationException($"{name} is required.");
    if ((await staff.List(default)).Any(x => x.Active && x.Roles.Contains(Restaurant.Domain.StaffRoles.Owner)))
        throw new InvalidOperationException("An active owner already exists. Manage staff from the dashboard.");
    await staff.Create(new(Setting("OWNER_EMAIL"), Setting("OWNER_NAME"), Setting("OWNER_PASSWORD"), [Restaurant.Domain.StaffRoles.Owner]), default);
    // A new database has no restaurant profile yet; the public profile and the opening-hours time zone read it.
    var business = scope.ServiceProvider.GetRequiredService<BusinessDbContext>();
    if (!await business.Restaurants.AnyAsync()) { business.Restaurants.Add(new Restaurant.Domain.RestaurantProfile()); await business.SaveChangesAsync(); }
    Console.WriteLine("Owner account created.");
    return;
}
if (args.Contains("--reset-owner-password")) {
    // Recovery when the only owner cannot sign in. Needs the database connection, so only someone with server access can use it.
    using var scope = app.Services.CreateScope();
    var staff = scope.ServiceProvider.GetRequiredService<IStaffService>();
    string Setting(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value
        : throw new InvalidOperationException($"{name} is required.");
    await staff.ResetOwnerPassword(Setting("OWNER_EMAIL"), Setting("OWNER_PASSWORD"), default);
    Console.WriteLine("Owner password reset. Sign in with the new password.");
    return;
}
if (args.Contains("--migrate")) {
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<BusinessDbContext>();
    if (args.Contains("--reset-test-database")) {
        // Deletes everything, so it only ever works on a local database that is named as a test database.
        var target = new Npgsql.NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        if (!app.Environment.IsDevelopment() || target.Host is not ("localhost" or "127.0.0.1") || target.Database?.EndsWith("_test", StringComparison.Ordinal) != true)
            throw new InvalidOperationException("Only a local development database whose name ends in _test can be reset.");
        await db.Database.EnsureDeletedAsync();
    }
    await db.Database.MigrateAsync();
    if (args.Contains("--seed")) {
        if (!app.Environment.IsDevelopment()) throw new InvalidOperationException("Sample seeds are development-only.");
        if (!await db.Restaurants.AnyAsync()) db.Restaurants.Add(new Restaurant.Domain.RestaurantProfile());
        if (!await db.MenuCategories.AnyAsync()) {
            var mains = new Restaurant.Domain.MenuCategory("Main dishes");
            var drinks = new Restaurant.Domain.MenuCategory("Drinks");
            db.MenuCategories.AddRange(mains, drinks);
            db.MenuItems.AddRange(
                new Restaurant.Domain.MenuItem(mains.Id, "Jollof rice with chicken", "Spiced jollof rice, grilled chicken, and fresh slaw.", 5500),
                new Restaurant.Domain.MenuItem(mains.Id, "Waakye bowl", "Rice and beans with egg, spaghetti, and shito.", 4500),
                new Restaurant.Domain.MenuItem(mains.Id, "Banku with tilapia", "Two balls of banku, grilled tilapia, and pepper sauce.", 8500),
                new Restaurant.Domain.MenuItem(drinks.Id, "Sobolo", "Chilled hibiscus drink with ginger and pineapple.", 1500));
        }
        await db.SaveChangesAsync();
    }
    return;
}
await app.RunAsync();

public partial class Program { }
public sealed class DatabaseHealthCheck(BusinessDbContext db, ILogger<DatabaseHealthCheck> logger) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try {
            // A query detects missing migrations as well as network failures.
            await db.Restaurants.AsNoTracking().AnyAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        } catch (Exception ex) {
            logger.LogWarning("Database readiness failed ({ExceptionType}).", ex.GetType().Name);
            return HealthCheckResult.Unhealthy("Database unavailable or migrations missing.");
        }
    }
}
