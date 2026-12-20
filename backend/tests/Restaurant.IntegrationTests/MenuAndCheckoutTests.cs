using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;
using static Restaurant.IntegrationTests.Scenario;

namespace Restaurant.IntegrationTests;

public sealed class MenuAndCheckoutTests(ApiFixture fixture) : IClassFixture<ApiFixture>
{
    private static MultipartFormDataContent Upload(byte[] bytes) => new() { { new ByteArrayContent(bytes), "file", "photo.png" } };

    [Fact]
    public async Task MenuItemsCanBeCreatedEditedArchivedAndRecreated()
    {
        var s = await Start(fixture);
        var item = await s.Item(variants: [new(null, "Large", 8000)], addons: [new(null, "Egg", 500)]);
        var edit = s.Dish(6000, variants: [new(item.Variants[0].Id, "Extra large", 9000)]);
        var edited = await Read<MenuItemDto>(await s.Owner.PutAsJsonAsync($"/api/v1/menu/items/{item.Id}", edit));
        Assert.Equal((6000, item.Variants[0].Id, "Extra large", 9000), (edited.PriceMinor, edited.Variants[0].Id, edited.Variants[0].Name, edited.Variants[0].PriceMinor));
        Assert.Empty(edited.Addons);

        Assert.Equal(HttpStatusCode.Conflict, (await s.Owner.PostAsJsonAsync("/api/v1/menu/items", s.Dish())).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Owner.DeleteAsync($"/api/v1/menu/items/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Anonymous().GetAsync($"/api/v1/menu/items/{item.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await s.Owner.DeleteAsync($"/api/v1/menu/categories/{s.CategoryId}")).StatusCode);
        await s.Item();
        Assert.True(await fixture.Db(db => db.AuditLogs.AnyAsync(x => x.ResourceId == item.Id.ToString() && x.Action == "menu.item_removed")));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(100_000_001)]
    public async Task InvalidPricesAreRejected(long price)
    {
        var s = await Start(fixture);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Owner.PostAsJsonAsync("/api/v1/menu/items", s.Dish(price))).StatusCode);
    }

    [Fact]
    public async Task KitchenMayToggleAvailabilityButNotEditTheMenu()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var kitchen = await fixture.Staff(StaffRoles.Kitchen);
        var changed = await Read<MenuItemDto>(await kitchen.PatchAsJsonAsync($"/api/v1/menu/items/{item.Id}/availability", new AvailabilityRequest(false)));
        Assert.False(changed.Available);
        Assert.Equal(HttpStatusCode.Forbidden, (await kitchen.PutAsJsonAsync($"/api/v1/menu/items/{item.Id}", s.Dish())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Add((await s.Customer()).Id, new(item.Id, 1, null))).StatusCode);
    }

    [Fact]
    public async Task MenuImagesAreCheckedByContentStoredPubliclyAndReplaced()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var path = $"/api/v1/menu/items/{item.Id}/image";
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Owner.PutAsync(path, Upload("<script>alert(1)</script>"u8.ToArray()))).StatusCode);
        var first = await Read<MenuItemDto>(await s.Owner.PutAsync(path, Upload(UniquePng())));
        var second = await Read<MenuItemDto>(await s.Owner.PutAsync(path, Upload(UniquePng())));
        Assert.StartsWith("https://", second.ImageUrl);
        Assert.NotEqual(first.ImageUrl, second.ImageUrl);
        Assert.DoesNotContain(fixture.Storage.Files.Keys, first.ImageUrl!.EndsWith);
        Assert.Null((await Read<MenuItemDto>(await s.Owner.DeleteAsync(path))).ImageUrl);
    }

    [Fact]
    public async Task ImagesOverTheLimitAreRejected()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var response = await s.Owner.PutAsync($"/api/v1/menu/items/{item.Id}/image", Upload([.. Png, .. new byte[5 * 1024 * 1024]]));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task VariantsAndAddonsSetThePriceAndMustBelongToTheDish()
    {
        var s = await Start(fixture);
        var item = await s.Item(5000, variants: [new(null, "Large", 8000)], addons: [new(null, "Egg", 500), new(null, "Fish", 1500)]);
        var customer = await s.Customer();
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Add(customer.Id, new(item.Id, 1, null))).StatusCode); // size missing
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Add(customer.Id, new(item.Id, 1, null, Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Add(customer.Id, new(item.Id, 1, null, item.Variants[0].Id, [Guid.NewGuid()]))).StatusCode);
        var addons = item.Addons.Select(x => x.Id).ToArray();
        var line = await Read<CartItemDto>(await s.Add(customer.Id, new(item.Id, 2, null, item.Variants[0].Id, addons)));
        Assert.Equal((10_000, 20_000, "Large, + Egg, + Fish"), (line.UnitPriceMinor, line.LineTotalMinor, line.Options));
        await s.Add(customer.Id, new(item.Id, 1, null, item.Variants[0].Id, addons.Reverse().ToArray()));
        var order = await Read<OrderDto>(await s.Checkout(customer.Id));
        Assert.Equal((3, "Large, + Egg, + Fish"), (Assert.Single(order.Items).Quantity, order.Items[0].Options));
    }

    [Fact]
    public async Task CartLinesCanBeChangedRemovedAndCleared()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var customer = await s.Customer();
        var line = await Read<CartItemDto>(await s.Add(customer.Id, new(item.Id, 1, "No pepper")));
        var path = $"/api/v1/customers/{customer.Id}/cart";
        Assert.Equal(15_000, (await Read<CartDto>(await s.Bot.PatchAsJsonAsync($"{path}/items/{line.Id}", new UpdateCartItemRequest(3)))).SubtotalMinor);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Bot.PatchAsJsonAsync($"{path}/items/{line.Id}", new UpdateCartItemRequest(51))).StatusCode);
        for (var i = 0; i < 2; i++) // Removing twice is harmless, because messages can be repeated.
            Assert.Empty((await Read<CartDto>(await s.Bot.DeleteAsync($"{path}/items/{line.Id}"))).Items);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Bot.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Checkout(customer.Id)).StatusCode);
    }

    [Fact]
    public async Task DeliveryUsesTheConfiguredFeeAndNeedsAnAddress()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var customer = await s.Customer();
        await s.Add(customer.Id, new(item.Id, 1, null));
        (await s.Settings(fee: 2300)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Checkout(customer.Id, "Delivery")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Checkout(customer.Id, "Teleport")).StatusCode);
        var order = await Read<OrderDto>(await s.Checkout(customer.Id, "Delivery", "East Legon"));
        Assert.Equal((2300, 7300), (order.DeliveryFeeMinor, order.TotalMinor));
        Assert.Matches(@"^RST-\d{8}-\d{4}$", order.OrderNumber);
    }

    [Fact]
    public async Task CheckoutIsRefusedWhenClosedPausedOrDeliveryIsOff()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var customer = await s.Customer();
        await s.Add(customer.Id, new(item.Id, 1, null));
        await s.Settings(closed: true);
        Assert.Contains("closed", await (await s.Checkout(customer.Id)).Content.ReadAsStringAsync());
        await s.Settings(paused: true);
        Assert.Contains("paused", await (await s.Checkout(customer.Id)).Content.ReadAsStringAsync());
        await s.Settings(delivery: false);
        Assert.Contains("Delivery is not available", await (await s.Checkout(customer.Id, "Delivery", "Osu")).Content.ReadAsStringAsync());
        (await s.Checkout(customer.Id)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task ChangedPricesMustBeSeenByTheCustomerBeforeCheckout()
    {
        var s = await Start(fixture);
        var item = await s.Item(5000);
        var customer = await s.Customer();
        await s.Add(customer.Id, new(item.Id, 2, null));
        (await s.Owner.PutAsJsonAsync($"/api/v1/menu/items/{item.Id}", s.Dish(6000))).EnsureSuccessStatusCode();
        var refused = await s.Checkout(customer.Id);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("120.00", await refused.Content.ReadAsStringAsync());
        Assert.Equal(12_000, (await Read<OrderDto>(await s.Checkout(customer.Id))).TotalMinor);
    }

    [Fact]
    public async Task TheBestEligiblePromotionIsApplied()
    {
        var s = await Start(fixture);
        var now = DateTimeOffset.UtcNow;
        async Task<PromotionDto> Promo(string name, int percent, long minimum, bool active = true) => await Read<PromotionDto>(
            await s.Owner.PostAsJsonAsync("/api/v1/menu/promotions", new SavePromotionRequest(name, percent, minimum, now.AddDays(-1), now.AddDays(1), active)));
        var promos = new[] { await Promo("Ten", 10, 0), await Promo("Twenty", 20, 9_000), await Promo("Huge", 90, 0, active: false) };
        var large = await s.Order(9_999);
        var small = await s.Order(5_000);
        foreach (var p in promos) (await s.Owner.DeleteAsync($"/api/v1/menu/promotions/{p.Id}")).EnsureSuccessStatusCode();
        Assert.Equal(("Twenty", 1999, 8000), (large.PromotionName, large.DiscountMinor, large.TotalMinor));
        Assert.Equal(("Ten", 500), (small.PromotionName, small.DiscountMinor));
    }

    [Fact]
    public async Task StockIsNeverOversoldAndReturnsOnCancellation()
    {
        var s = await Start(fixture);
        var item = await s.Item(stock: 3);
        var customers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Customer()));
        foreach (var c in customers) (await s.Add(c.Id, new(item.Id, 1, null))).EnsureSuccessStatusCode();
        var results = await Task.WhenAll(customers.Select(c => s.Checkout(c.Id)));
        Assert.Equal(3, results.Count(x => x.IsSuccessStatusCode));
        Assert.All(results.Where(x => !x.IsSuccessStatusCode), x => Assert.Equal(HttpStatusCode.BadRequest, x.StatusCode));
        Assert.False((await fixture.Anonymous().GetFromJsonAsync<MenuItemDto>($"/api/v1/menu/items/{item.Id}"))!.Available);

        var orders = await Task.WhenAll(results.Where(x => x.IsSuccessStatusCode).Select(Read<OrderDto>));
        Assert.Equal(3, orders.Select(x => x.OrderNumber).Distinct().Count());
        (await s.Owner.PostAsJsonAsync($"/api/v1/orders/{orders[0].Id}/cancel", new { reason = "Changed mind" })).EnsureSuccessStatusCode();
        Assert.Equal(1, await fixture.Db(db => db.MenuItems.Where(x => x.Id == item.Id).Select(x => x.StockQuantity).SingleAsync()));
        Assert.False((await s.Owner.PostAsJsonAsync($"/api/v1/orders/{orders[0].Id}/cancel", new { })).IsSuccessStatusCode);
        Assert.Equal(1, await fixture.Db(db => db.MenuItems.Where(x => x.Id == item.Id).Select(x => x.StockQuantity).SingleAsync()));
    }

    [Fact]
    public async Task ConcurrentCheckoutOfOneCartCreatesOneOrder()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var customer = await s.Customer();
        await s.Add(customer.Id, new(item.Id, 1, null));
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => s.Checkout(customer.Id)));
        Assert.Single(results, x => x.IsSuccessStatusCode);
        Assert.Equal(1, await fixture.Db(db => db.Orders.CountAsync(x => x.CustomerId == customer.Id)));
    }

    [Fact]
    public async Task ParallelFirstMessagesAndAdditionsLoseNothing()
    {
        var s = await Start(fixture);
        var item = await s.Item();
        var number = Phone();
        var customers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Customer(number)));
        var id = Assert.Single(customers.Select(x => x.Id).Distinct());
        foreach (var response in await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Add(id, new(item.Id, 1, null))))) response.EnsureSuccessStatusCode();
        Assert.Equal(5, Assert.Single((await s.Bot.GetFromJsonAsync<CartDto>($"/api/v1/customers/{id}/cart"))!.Items).Quantity);
    }

    [Fact]
    public async Task OnlyTheOwnerMayChangeWhereCustomersSendMoney()
    {
        var s = await Start(fixture);
        var details = new PaymentDetailsDto("Test Bank", "000", "Kitchen", "0240000000", "Kitchen");
        var manager = await fixture.Staff(StaffRoles.Manager);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync("/api/v1/settings/payment-details", details)).StatusCode);
        (await s.Owner.PutAsJsonAsync("/api/v1/settings/payment-details", details)).EnsureSuccessStatusCode();
        Assert.Equal("0240000000", (await s.Bot.GetFromJsonAsync<PaymentDetailsDto>("/api/v1/payments/details"))!.MoMoNumber);
    }
}
