using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Application;
using Restaurant.Domain;
using Restaurant.Infrastructure;
using Testcontainers.PostgreSql;
namespace Restaurant.IntegrationTests;

// Without TEST_DATABASE_CONNECTION, Docker creates and destroys an isolated PostgreSQL database.
// An explicit database is accepted only when its name ends in _test. It is never dropped.
public sealed class ApiFixture : IAsyncLifetime
{
    public const string ServiceToken = "integration-service-token-0123456789";
    public const string Password = "correct-horse-battery";
    private PostgreSqlContainer? container;
    public FakeStorage Storage { get; } = new();
    public FakePaystack Paystack { get; } = new();
    public FakeWhatsApp WhatsApp { get; } = new();
    public FakeN8n N8n { get; } = new();
    /// <summary>For tests that manage databases themselves; the API never has these rights.</summary>
    public string OwnerConnection { get; private set; } = "";
    public TestClock Clock { get; } = new();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public async Task InitializeAsync()
    {
        var connection = Environment.GetEnvironmentVariable("TEST_DATABASE_CONNECTION");
        if (connection is null) {
            container = new PostgreSqlBuilder().WithImage("postgres:17.6-alpine").WithDatabase("restaurant_test").Build();
            await container.StartAsync(); connection = container.GetConnectionString();
        } else if (!new Npgsql.NpgsqlConnectionStringBuilder(connection).Database!.EndsWith("_test", StringComparison.Ordinal))
            throw new InvalidOperationException("Integration databases must end in _test.");
        OwnerConnection = connection;
        // Migrations run as the owner. The API then connects with the same restricted role as in the hosted environment.
        await using (var owner = new BusinessDbContext(new DbContextOptionsBuilder<BusinessDbContext>().UseNpgsql(connection).Options))
        {
            await owner.Database.MigrateAsync();
            if (container is not null)
            {
                await owner.Database.ExecuteSqlRawAsync("CREATE ROLE restaurant_api_test LOGIN PASSWORD 'restricted'");
                await owner.Database.ExecuteSqlRawAsync(await File.ReadAllTextAsync(Repository("database/scripts/grant-restaurant-api-access.sql")));
                connection = new Npgsql.NpgsqlConnectionStringBuilder(connection) { Username = "restaurant_api_test", Password = "restricted" }.ConnectionString;
            }
        }
        // Created with the API's own rights, as on a fresh hosted database.
        await using (var api = new BusinessDbContext(new DbContextOptionsBuilder<BusinessDbContext>().UseNpgsql(connection).Options))
            if (!await api.Restaurants.AnyAsync()) { api.Restaurants.Add(new RestaurantProfile()); await api.SaveChangesAsync(); }
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => {
            b.UseEnvironment("Testing");
            // Host settings are visible during minimal-host startup, before DI registration.
            b.UseSetting("ConnectionStrings:DefaultConnection", connection);
            b.UseSetting("Automation:SharedSecret", ServiceToken);
            foreach (var limit in new[] { "Login", "Anonymous", "User", "Webhook" }) b.UseSetting($"RateLimits:{limit}PerMinute", "100000");
            b.ConfigureTestServices(services => {
                services.AddSingleton<IMediaStorage>(Storage);
                services.AddSingleton<TimeProvider>(Clock);
                // The real adapters run; only the network is replaced.
                services.AddHttpClient<IPaymentGateway, PaystackGateway>().ConfigurePrimaryHttpMessageHandler(() => Paystack);
                services.AddHttpClient<IWhatsAppMedia, WhatsAppMedia>().ConfigurePrimaryHttpMessageHandler(() => WhatsApp);
                services.AddHttpClient<NotificationService>().ConfigurePrimaryHttpMessageHandler(() => N8n);
            });
            b.UseSetting("Worker:Enabled", "false"); // Tests run maintenance explicitly.
            b.UseSetting("Paystack:SecretKey", FakePaystack.Key);
            b.UseSetting("Automation:NotificationsUrl", "http://n8n.test/webhook/notify");
            b.UseSetting("Automation:StaffAlertsUrl", "http://n8n.test/webhook/staff");
            b.UseSetting("Automation:MetaBridgeToken", FakeN8n.Token);
            b.UseSetting("Meta:AccessToken", FakeWhatsApp.Token);
            b.UseSetting("Meta:GraphVersion", "v99.0");
            b.UseSetting("Meta:TestMode", "true");
            b.UseSetting("Meta:VerifyToken", "integration-test-verify-token");
            b.UseSetting("Meta:AppSecret", "integration-test-app-secret");
            b.UseSetting("Meta:PhoneNumberId", "123456789");
            b.UseSetting("Meta:AllowedTestRecipient", "233201234567");
        });
    }
    private static string Repository(string path)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "global.json"))) folder = folder.Parent;
        return Path.Combine(folder?.FullName ?? throw new InvalidOperationException("Repository root not found."), path);
    }
    public HttpClient Anonymous() => Factory.CreateClient();
    public HttpClient Automation()
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Restaurant-Service-Token", ServiceToken);
        return client;
    }
    /// <summary>Creates a real staff account with the role and signs in through the API.</summary>
    public async Task<HttpClient> Staff(params string[] roles)
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        using (var scope = Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<IStaffService>().Create(new(email, string.Join(" ", roles) + " Tester", Password, roles), default);
        var client = Factory.CreateClient();
        var login = await (await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest(email, Password))).Content.ReadFromJsonAsync<LoginResult>();
        client.DefaultRequestHeaders.Authorization = new("Bearer", login!.Token);
        return client;
    }
    public async Task<MaintenanceReport> Maintain()
    {
        using var scope = Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IMaintenanceService>().Run(default);
    }
    public async Task<T> Db<T>(Func<BusinessDbContext, Task<T>> work)
    {
        using var scope = Factory.Services.CreateScope();
        return await work(scope.ServiceProvider.GetRequiredService<BusinessDbContext>());
    }
    public async Task DisposeAsync() { await Factory.DisposeAsync(); if (container is not null) await container.DisposeAsync(); }
}
public sealed class ApiTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    [Theory][InlineData("/health/live")][InlineData("/health/ready")]
    public async Task HealthIsAvailable(string path) => Assert.Equal(HttpStatusCode.OK, (await fixture.Factory.CreateClient().GetAsync(path)).StatusCode);
    [Fact] public async Task StatusCannotAdvertiseLivePayments() {
        var status = await fixture.Factory.CreateClient().GetFromJsonAsync<SystemStatusDto>("/api/v1/system/status");
        Assert.Equal("Test", status!.PaymentMode);
    }
    [Fact] public async Task InvalidPaginationReturnsProblem() => Assert.Equal(HttpStatusCode.BadRequest,
        (await fixture.Factory.CreateClient().GetAsync("/api/v1/menu/items?pageSize=101")).StatusCode);
    [Fact] public async Task RestaurantComesFromDatabase() {
        var profile = await fixture.Factory.CreateClient().GetFromJsonAsync<RestaurantDto>("/api/v1/restaurant");
        Assert.Equal("GHS", profile!.Currency);
    }
    [Fact] public async Task MigrationCreatesRelationalConstraints() {
        using var scope = fixture.Factory.Services.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<BusinessDbContext>();
        db.MenuItems.Add(new MenuItem(Guid.NewGuid(), "Unknown category", "", 100));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
    [Fact] public async Task ModelMatchesMigrations() {
        await using var db = new BusinessDbContext(new DbContextOptionsBuilder<BusinessDbContext>().UseNpgsql(fixture.OwnerConnection).Options);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }
}
