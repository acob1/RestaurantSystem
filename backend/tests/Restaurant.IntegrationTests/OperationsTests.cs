using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Restaurant.Application;
using Restaurant.Domain;
using static Restaurant.IntegrationTests.Scenario;

namespace Restaurant.IntegrationTests;

public sealed class OperationsTests(ApiFixture fixture) : IClassFixture<ApiFixture>, IAsyncLifetime
{
    private Scenario s = null!;
    public async Task InitializeAsync()
    {
        fixture.Clock.Offset = TimeSpan.Zero;
        s = await Start(fixture);
        while ((await fixture.Maintain()).NotificationsSent > 0) { }
        fixture.N8n.Reset();
    }
    public Task DisposeAsync() { fixture.Clock.Offset = TimeSpan.Zero; fixture.N8n.Reset(); return Task.CompletedTask; }

    private async Task<OrderDto> Paid()
    {
        var order = await s.Order();
        var payment = await Read<PaymentInitializedDto>(await s.Bot.PostAsJsonAsync("/api/v1/payments/initialize", new InitializePaymentRequest(order.Id, "Paystack")));
        fixture.Paystack.Pay(payment.Reference, order.TotalMinor);
        (await s.Bot.PostAsync($"/api/v1/payments/{payment.PaymentAttemptId}/check", null)).EnsureSuccessStatusCode();
        return order;
    }
    private Task<HttpResponseMessage> Move(HttpClient client, Guid order, string status) => client.PatchAsJsonAsync($"/api/v1/orders/{order}/status", new UpdateOrderStatusRequest(status, null));
    private Task<NotificationDelivery> Delivery(string text) => fixture.Db(db => db.NotificationDeliveries.AsNoTracking().SingleAsync(x => x.Text.Contains(text)));

    [Fact]
    public async Task TheKitchenMovesAPaidOrderAndTheCustomerHearsEachStepOnce()
    {
        var order = await Paid();
        var kitchen = await fixture.Staff(StaffRoles.Kitchen);
        Assert.Equal(HttpStatusCode.BadRequest, (await Move(kitchen, order.Id, "Completed")).StatusCode);
        foreach (var status in new[] { "Accepted", "Preparing", "Ready", "Completed" }) (await Move(kitchen, order.Id, status)).EnsureSuccessStatusCode();
        await Task.WhenAll(fixture.Maintain(), fixture.Maintain());
        await fixture.Maintain();
        var messages = fixture.N8n.Sent.Where(x => x.Text.Contains(order.OrderNumber)).ToList();
        Assert.Equal(4, messages.Count(x => x.Path == "/webhook/notify")); // Paid, Preparing, Ready, Completed
        Assert.Contains("New paid order", Assert.Single(messages, x => x.Path == "/webhook/staff").Text);
        Assert.Null(messages.Single(x => x.Path == "/webhook/staff").To);
        Assert.Equal(messages.Count, messages.Select(x => x.DeliveryId).Distinct().Count());
        var history = await Read<List<OrderHistoryDto>>(await kitchen.GetAsync($"/api/v1/orders/{order.Id}/history"));
        Assert.Equal("Kitchen Tester", history.Last(x => x.To == "Completed").ChangedBy);
    }

    [Theory]
    [InlineData("Paid")]
    [InlineData("Refunded")]
    [InlineData("PaymentUnderReview")]
    public async Task NobodyCanSetAPaymentStatusByHand(string status)
    {
        var order = await s.Order();
        Assert.Equal(HttpStatusCode.BadRequest, (await Move(s.Owner, order.Id, status)).StatusCode);
    }

    [Fact]
    public async Task UnconfirmedSendsWaitForAPersonAndAreNeverRepeatedAutomatically()
    {
        var order = await Paid();
        fixture.N8n.Mode = "timeout";
        await fixture.Maintain();
        fixture.N8n.Mode = "sent";
        fixture.Clock.Offset = TimeSpan.FromHours(1);
        await fixture.Maintain();
        var delivery = await Delivery($"Payment confirmed for {order.OrderNumber}");
        Assert.Equal(DeliveryState.Uncertain, delivery.State);
        Assert.Single(fixture.N8n.Sent, x => x.DeliveryId == delivery.Id);
        Assert.Contains(await Read<List<EventDto>>(await s.Bot.GetAsync("/api/v1/internal/events")), x => x.Id == delivery.Id);
        Assert.Equal(HttpStatusCode.NoContent, (await s.Owner.PostAsync($"/api/v1/internal/events/{delivery.Id}/retry", null)).StatusCode);
        await fixture.Maintain();
        Assert.Equal(DeliveryState.Sent, (await Delivery($"Payment confirmed for {order.OrderNumber}")).State);
        Assert.Equal(HttpStatusCode.NotFound, (await s.Owner.PostAsync($"/api/v1/internal/events/{delivery.Id}/retry", null)).StatusCode);
    }

    [Theory]
    [InlineData("offline")]
    [InlineData("unpublished")]
    [InlineData("refused")]
    public async Task DefiniteFailuresAreRetriedThenStop(string mode)
    {
        var order = await Paid();
        var text = $"Payment confirmed for {order.OrderNumber}";
        fixture.N8n.Mode = mode;
        await fixture.Maintain();
        Assert.Equal(DeliveryState.Pending, (await Delivery(text)).State);
        for (var i = 1; i <= 5; i++) { fixture.Clock.Offset = TimeSpan.FromMinutes(Math.Pow(2, i) * 2); await fixture.Maintain(); }
        var delivery = await Delivery(text);
        Assert.Equal((DeliveryState.Dead, 5), (delivery.State, delivery.Attempts));
    }

    [Fact]
    public async Task ASleepingN8nDelaysMessagesWithoutUsingUpAttemptsAndOldNewsIsDropped()
    {
        var order = await Paid();
        fixture.N8n.Ready = false;
        await fixture.Maintain();
        Assert.Equal((DeliveryState.Pending, 0), ((await Delivery($"Payment confirmed for {order.OrderNumber}")).State, (await Delivery($"Payment confirmed for {order.OrderNumber}")).Attempts));
        fixture.N8n.Ready = true;
        fixture.Clock.Offset = TimeSpan.FromHours(7);
        await fixture.Maintain();
        Assert.Equal(DeliveryState.Skipped, (await Delivery($"Payment confirmed for {order.OrderNumber}")).State);
        Assert.Empty(fixture.N8n.Sent);
    }

    [Fact]
    public async Task ReportsAndOverviewAddUpAndHideMoneyFromTheKitchen()
    {
        var before = await Read<ReportDto>(await s.Owner.GetAsync("/api/v1/reports"));
        var order = await Paid();
        var after = await Read<ReportDto>(await s.Bot.GetAsync("/api/v1/reports"));
        Assert.Equal(order.TotalMinor, after.Days[0].RevenueMinor - before.Days[0].RevenueMinor);
        Assert.Equal(1, after.Days[0].Orders - before.Days[0].Orders);
        Assert.Contains("test payments", after.Summary);
        Assert.Equal(7, (await Read<ReportDto>(await s.Owner.GetAsync($"/api/v1/reports?from=2026-01-01&to=2026-01-07"))).Days.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Owner.GetAsync("/api/v1/reports?from=2026-01-07&to=2026-01-01")).StatusCode);
        Assert.NotNull((await Read<OverviewDto>(await s.Owner.GetAsync("/api/v1/overview"))).RevenueTodayMinor);
        Assert.Null((await Read<OverviewDto>(await (await fixture.Staff(StaffRoles.Kitchen)).GetAsync("/api/v1/overview"))).RevenueTodayMinor);
    }

    [Fact]
    public async Task ASignedPhotoMessageIsSavedWithItsMediaReference()
    {
        var id = "wamid." + Guid.NewGuid().ToString("N");
        var body = JsonSerializer.Serialize(new { @object = "whatsapp_business_account", entry = new[] { new { changes = new[] { new { field = "messages", value = new {
            metadata = new { phone_number_id = "123456789" }, messages = new[] { new { id, from = "233201234567", type = "image", image = new { id = "5550001", mime_type = "image/jpeg", caption = "My receipt" } } } } } } } } });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/whatsapp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("X-Hub-Signature-256", "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData("integration-test-app-secret"u8.ToArray(), Encoding.UTF8.GetBytes(body))));
        (await fixture.Anonymous().SendAsync(request)).EnsureSuccessStatusCode();
        var saved = await fixture.Db(db => db.MetaWebhookEvents.AsNoTracking().SingleAsync(x => x.MessageId == id));
        Assert.Equal(("My receipt", "5550001", null), (saved.Text, saved.MediaId, saved.MediaOutcome));
    }
}
