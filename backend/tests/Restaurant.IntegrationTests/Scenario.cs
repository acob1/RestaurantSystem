using System.Net.Http.Json;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.IntegrationTests;

/// <summary>Builds real data through the API so each test owns its dishes and customer.</summary>
public sealed class Scenario(ApiFixture fixture)
{
    private static long phone = 233_500_000_000;
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0, 0, 0];
    public HttpClient Bot { get; } = fixture.Automation();
    public HttpClient Owner { get; private set; } = null!;
    public Guid CategoryId { get; private set; }

    public static byte[] UniquePng() => [.. Png, .. Guid.NewGuid().ToByteArray()];

    public static async Task<Scenario> Start(ApiFixture fixture)
    {
        var s = new Scenario(fixture) { Owner = await fixture.Staff(StaffRoles.Owner) };
        s.CategoryId = (await Read<CategoryDto>(await s.Owner.PostAsJsonAsync("/api/v1/menu/categories", new SaveCategoryRequest("Cat " + Guid.NewGuid(), 1)))).Id;
        await s.Settings();
        return s;
    }

    /// <summary>Always-open settings unless a test says otherwise.</summary>
    public async Task<HttpResponseMessage> Settings(long fee = 1500, bool delivery = true, bool paused = false, bool closed = false) =>
        await Owner.PutAsJsonAsync("/api/v1/settings", new SaveSettingsRequest("Accra Kitchen", fee, delivery, paused, "Osu", 120,
            Enum.GetNames<DayOfWeek>().Select(x => new DayHoursDto(x, "00:00", "00:00", closed)).ToArray()));

    public SaveMenuItemRequest Dish(long price = 5000, int? stock = null, MenuOptionRequest[]? variants = null, MenuOptionRequest[]? addons = null, string? name = null) =>
        new(CategoryId, name ?? "Jollof", "Rice", price, true, "Contains fish", 20, stock, variants, addons);
    public async Task<MenuItemDto> Item(long price = 5000, int? stock = null, MenuOptionRequest[]? variants = null, MenuOptionRequest[]? addons = null, string? name = null) =>
        await Read<MenuItemDto>(await Owner.PostAsJsonAsync("/api/v1/menu/items", Dish(price, stock, variants, addons, name)));

    public static string Phone() => Interlocked.Increment(ref phone).ToString();
    public async Task<CustomerDto> Customer(string? number = null) =>
        (await Read<SessionResult>(await Bot.PostAsJsonAsync("/api/v1/conversations/session", new { whatsAppId = number ?? Phone() }))).Customer;
    private sealed record SessionResult(CustomerDto Customer);
    public Task<HttpResponseMessage> Add(Guid customer, AddToCartRequest request) => Bot.PostAsJsonAsync($"/api/v1/customers/{customer}/cart/items", request);
    public Task<HttpResponseMessage> Checkout(Guid customer, string fulfillment = "Pickup", string? address = null) =>
        Bot.PostAsJsonAsync($"/api/v1/customers/{customer}/checkout", new CheckoutRequest(fulfillment, address, null, null));

    public async Task<OrderDto> Order(long price = 5000, int? stock = null, int quantity = 1)
    {
        var item = await Item(price, stock, name: "Dish " + Guid.NewGuid());
        var customer = await Customer();
        (await Add(customer.Id, new(item.Id, quantity, null))).EnsureSuccessStatusCode();
        return await Read<OrderDto>(await Checkout(customer.Id));
    }

    public static async Task<T> Read<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {text}");
        return System.Text.Json.JsonSerializer.Deserialize<T>(text, System.Text.Json.JsonSerializerOptions.Web)!;
    }
}
