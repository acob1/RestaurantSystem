using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Restaurant.Application;
using Restaurant.Domain;
using Restaurant.Infrastructure;
using static Restaurant.IntegrationTests.Scenario;

namespace Restaurant.IntegrationTests;

public sealed class PaymentTests(ApiFixture fixture) : IClassFixture<ApiFixture>, IAsyncLifetime
{
    private Scenario s = null!;
    private HttpClient finance = null!;
    public async Task InitializeAsync()
    {
        fixture.Clock.Offset = TimeSpan.Zero;
        fixture.Paystack.Down = fixture.Paystack.LoseRefundAnswers = fixture.WhatsApp.Down = false;
        fixture.Paystack.NextRefundStatus = "pending";
        s = await Start(fixture);
        finance = await fixture.Staff(StaffRoles.Finance);
    }
    public Task DisposeAsync() { fixture.Clock.Offset = TimeSpan.Zero; return Task.CompletedTask; }

    private Task<HttpResponseMessage> Initialize(Guid order, string method) => s.Bot.PostAsJsonAsync("/api/v1/payments/initialize", new InitializePaymentRequest(order, method));
    private async Task<PaymentInitializedDto> Pay(OrderDto order, string method = "Paystack") => await Read<PaymentInitializedDto>(await Initialize(order.Id, method));
    private async Task<string> Status(Guid order) => (await Read<OrderDto>(await s.Owner.GetAsync($"/api/v1/orders/{order}"))).Status;
    private async Task<PaymentAttemptDto> Payment(Guid id) => await Read<PaymentAttemptDto>(await s.Bot.GetAsync($"/api/v1/payments/{id}"));
    private async Task<ReconciliationItemDto?> Reconciled(Guid attempt) =>
        (await Read<List<ReconciliationItemDto>>(await finance.GetAsync("/api/v1/payments/reconciliation"))).SingleOrDefault(x => x.PaymentAttemptId == attempt);

    private static string Event(string type, string reference, long noise = 0) => JsonSerializer.Serialize(new { @event = type, data = new { id = noise, reference, transaction_reference = reference, status = "success" } });
    private async Task<HttpResponseMessage> Webhook(string body, string? signature = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/webhooks/paystack") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("x-paystack-signature", signature ?? Convert.ToHexStringLower(HMACSHA512.HashData(Encoding.UTF8.GetBytes(FakePaystack.Key), Encoding.UTF8.GetBytes(body))));
        return await fixture.Anonymous().SendAsync(request);
    }

    [Fact]
    public async Task ASignedNotificationIsConfirmedWithPaystackAndPaysTheOrderOnce()
    {
        var order = await s.Order(5000);
        var payment = await Pay(order);
        Assert.StartsWith("https://checkout.paystack.com/", payment.CheckoutUrl);
        Assert.Equal(payment, await Pay(order)); // Asking again returns the same link.
        fixture.Paystack.Pay(payment.Reference, 5000);
        var body = Event("charge.success", payment.Reference);
        Assert.Contains("true", await (await Webhook(body)).Content.ReadAsStringAsync());
        Assert.Equal("AwaitingPayment", await Status(order.Id));
        Assert.Contains("false", await (await Webhook(body)).Content.ReadAsStringAsync());
        await Webhook(Event("charge.success", payment.Reference, 1));
        await Task.WhenAll(fixture.Maintain(), fixture.Maintain());
        Assert.Equal("Paid", await Status(order.Id));
        Assert.Equal("Verified", (await Payment(payment.PaymentAttemptId)).Status);
        Assert.Equal(1, await fixture.Db(db => db.PaymentTransactions.CountAsync(x => x.PaymentAttemptId == payment.PaymentAttemptId)));
        Assert.Equal(1, await fixture.Db(db => db.OrderStatusHistories.CountAsync(x => x.OrderId == order.Id && x.ToStatus == OrderStatus.Paid)));
    }

    [Fact]
    public async Task UnsignedOrAlteredNotificationsAreRejectedAndStoredNowhere()
    {
        var body = Event("charge.success", "PAY-forged");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Webhook(body, "")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Webhook(body, new string('a', 128))).StatusCode);
        var valid = Convert.ToHexStringLower(HMACSHA512.HashData(Encoding.UTF8.GetBytes(FakePaystack.Key), Encoding.UTF8.GetBytes(body)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Webhook(body + " ", valid)).StatusCode);
        Assert.False(await fixture.Db(db => db.WebhookEvents.AnyAsync(x => x.Reference == "PAY-forged")));
    }

    [Theory]
    [InlineData(4999, "GHS", "test")]
    [InlineData(5000, "NGN", "test")]
    [InlineData(5000, "GHS", "live")]
    public async Task MoneyThatDoesNotMatchNeverPaysTheOrder(long amount, string currency, string domain)
    {
        var order = await s.Order(5000);
        var payment = await Pay(order);
        fixture.Paystack.Pay(payment.Reference, amount, currency: currency, domain: domain);
        for (var i = 0; i < 2; i++) (await s.Bot.PostAsync($"/api/v1/payments/{payment.PaymentAttemptId}/check", null)).EnsureSuccessStatusCode();
        Assert.Equal("AwaitingPayment", await Status(order.Id));
        var item = await Reconciled(payment.PaymentAttemptId);
        Assert.Equal("Mismatch", item!.Kind);
        Assert.Equal(HttpStatusCode.NoContent, (await finance.PostAsJsonAsync($"/api/v1/payments/reconciliation/{item.TransactionId}/resolve", new ResolveRequest("Customer contacted"))).StatusCode);
        Assert.Null(await Reconciled(payment.PaymentAttemptId));
    }

    [Fact]
    public async Task AFailedOrAbandonedCheckoutLeavesTheOrderUnpaid()
    {
        var order = await s.Order();
        var payment = await Pay(order);
        Assert.Equal("Processing", (await Read<PaymentAttemptDto>(await s.Bot.PostAsync($"/api/v1/payments/{payment.PaymentAttemptId}/check", null))).Status);
        fixture.Paystack.Pay(payment.Reference, 5000, "failed");
        Assert.Equal("Failed", (await Read<PaymentAttemptDto>(await s.Bot.PostAsync($"/api/v1/payments/{payment.PaymentAttemptId}/check", null))).Status);
        Assert.Equal("AwaitingPayment", await Status(order.Id));
        Assert.NotEqual(payment.Reference, (await Pay(order)).Reference);
    }

    [Fact]
    public async Task WhenPaystackIsDownTheLinkFailsCleanlyAndNotificationsWaitForRecovery()
    {
        var first = await s.Order();
        fixture.Paystack.Down = true;
        Assert.Equal(HttpStatusCode.BadRequest, (await Initialize(first.Id, "Paystack")).StatusCode);
        fixture.Paystack.Down = false;
        var payment = await Pay(first);
        fixture.Paystack.Pay(payment.Reference, 5000);
        await Webhook(Event("charge.success", payment.Reference));
        fixture.Paystack.Down = true;
        await fixture.Maintain();
        Assert.Equal("AwaitingPayment", await Status(first.Id));
        fixture.Paystack.Down = false;
        fixture.Clock.Offset = TimeSpan.FromMinutes(3);
        await fixture.Maintain();
        Assert.Equal("Paid", await Status(first.Id));
    }

    [Fact]
    public async Task AMissedNotificationIsFoundByPolling()
    {
        var order = await s.Order();
        var payment = await Pay(order);
        fixture.Paystack.Pay(payment.Reference, 5000);
        fixture.Clock.Offset = TimeSpan.FromMinutes(6);
        await fixture.Maintain();
        Assert.Equal("Paid", await Status(order.Id));
    }

    [Fact]
    public async Task UnpaidOrdersExpireReturnStockAndALatePaymentBecomesARefundDue()
    {
        var order = await s.Order(5000, stock: 4, quantity: 2);
        var payment = await Pay(order);
        Task<int?> Stock() => fixture.Db(db => db.MenuItems.Where(x => x.Id == order.Items[0].MenuItemId).Select(x => x.StockQuantity).SingleAsync());
        Assert.Equal(2, await Stock());
        fixture.Clock.Offset = TimeSpan.FromMinutes(121);
        await fixture.Maintain();
        Assert.Equal("Expired", await Status(order.Id));
        Assert.Equal(4, await Stock());
        fixture.Paystack.Pay(payment.Reference, 10_000);
        await Webhook(Event("charge.success", payment.Reference));
        await fixture.Maintain();
        Assert.Equal("Expired", await Status(order.Id));
        Assert.Equal("RefundDue", (await Reconciled(payment.PaymentAttemptId))!.Kind);
        Assert.Equal(HttpStatusCode.BadRequest, (await Initialize(order.Id, "MoMo")).StatusCode);
    }

    [Fact]
    public async Task AnOrderPaidAtTheLastMomentIsNotExpired()
    {
        var order = await s.Order();
        var payment = await Pay(order);
        fixture.Paystack.Pay(payment.Reference, 5000);
        fixture.Clock.Offset = TimeSpan.FromMinutes(121);
        await fixture.Maintain();
        Assert.Equal("Paid", await Status(order.Id));
    }

    [Fact]
    public async Task RefundsFinishOnlyWhenPaystackConfirmsAndAreNeverSentTwice()
    {
        var order = await s.Order();
        var payment = await Pay(order);
        fixture.Paystack.Pay(payment.Reference, 5000);
        await s.Bot.PostAsync($"/api/v1/payments/{payment.PaymentAttemptId}/check", null);
        var before = fixture.Paystack.RefundCount;
        fixture.Paystack.LoseRefundAnswers = true; // Paystack accepts it but the answer never arrives.
        Task<HttpResponseMessage> Refund() => finance.PostAsJsonAsync($"/api/v1/payments/{payment.PaymentAttemptId}/refund", new RefundRequest("Kitchen closed"));
        Assert.Equal("Verified", (await Read<PaymentAttemptDto>(await Refund())).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await Refund()).StatusCode);
        fixture.Paystack.FinishRefunds("processed");
        await Webhook(Event("refund.processed", payment.Reference));
        await fixture.Maintain();
        Assert.Equal(("Refunded", "Refunded"), ((await Payment(payment.PaymentAttemptId)).Status, await Status(order.Id)));
        Assert.Equal(1, fixture.Paystack.RefundCount - before);
        Assert.Equal(HttpStatusCode.BadRequest, (await Refund()).StatusCode);
    }

    [Fact]
    public async Task AFailedRefundIsReportedAndCanBeTriedAgain()
    {
        var order = await s.Order();
        var payment = await Pay(order);
        fixture.Paystack.Pay(payment.Reference, 5000);
        await s.Bot.PostAsync($"/api/v1/payments/{payment.PaymentAttemptId}/check", null);
        fixture.Paystack.NextRefundStatus = "failed";
        Task<HttpResponseMessage> Refund() => finance.PostAsJsonAsync($"/api/v1/payments/{payment.PaymentAttemptId}/refund", new RefundRequest("Wrong dish"));
        (await Refund()).EnsureSuccessStatusCode();
        Assert.Equal(("RefundProblem", "Paid"), ((await Reconciled(payment.PaymentAttemptId))!.Kind, await Status(order.Id)));
        fixture.Paystack.NextRefundStatus = "processed";
        Assert.Equal("Refunded", (await Read<PaymentAttemptDto>(await Refund())).Status);
        Assert.Null(await Reconciled(payment.PaymentAttemptId));
    }

    [Fact]
    public async Task PayingTwiceKeepsTheOrderAndFlagsTheSecondPayment()
    {
        var order = await s.Order();
        var online = await Pay(order);
        var review = await Receipt(order);
        await Read<PaymentReviewDto>(await Decide(review.Id, new(true, null, "MOMO" + Guid.NewGuid().ToString("N")[..10], 5000)));
        fixture.Paystack.Pay(online.Reference, 5000);
        await s.Bot.PostAsync($"/api/v1/payments/{online.PaymentAttemptId}/check", null);
        Assert.Equal("RefundDue", (await Reconciled(online.PaymentAttemptId))!.Kind);
        fixture.Paystack.NextRefundStatus = "processed";
        (await finance.PostAsJsonAsync($"/api/v1/payments/{online.PaymentAttemptId}/refund", new RefundRequest("Paid twice"))).EnsureSuccessStatusCode();
        Assert.Equal("Paid", await Status(order.Id));
    }

    // ---- Receipts ----
    private async Task<PaymentReviewDto> Receipt(OrderDto order, byte[]? image = null)
    {
        var payment = await Pay(order, "MoMo");
        (await Upload(payment.PaymentAttemptId, image ?? UniquePng())).EnsureSuccessStatusCode();
        return (await Pending()).Single(x => x.PaymentAttemptId == payment.PaymentAttemptId);
    }
    private Task<HttpResponseMessage> Upload(Guid attempt, byte[] image) => s.Bot.PostAsJsonAsync("/api/v1/payments/evidence", new UploadEvidenceRequest(attempt, "data:image/png;base64," + Convert.ToBase64String(image)));
    private async Task<IReadOnlyList<PaymentReviewDto>> Pending() => (await Read<Page<PaymentReviewDto>>(await finance.GetAsync("/api/v1/payments/reviews?pageSize=100"))).Items;
    private Task<HttpResponseMessage> Decide(Guid review, ReviewPaymentRequest request) => finance.PostAsJsonAsync($"/api/v1/payments/reviews/{review}/decision", request);

    [Fact]
    public async Task ReceiptsArePrivateAndOpenOnlyThroughAnAuditedShortLivedLink()
    {
        var review = await Receipt(await s.Order());
        Assert.Equal("PaymentUnderReview", review.OrderStatus);
        var receipt = Assert.Single(review.Receipts);
        var asset = await fixture.Db(db => db.PaymentEvidences.Where(x => x.Id == receipt.Id).Join(db.MediaAssets, e => e.MediaAssetId, m => m.Id, (e, m) => m).SingleAsync());
        Assert.Equal(("authenticated", null), (fixture.Storage.Files[asset.PublicId], asset.PublicUrl));
        var response = await finance.GetAsync($"/api/v1/payments/evidence/{receipt.Id}/access");
        Assert.True(response.Headers.CacheControl!.NoStore);
        var access = await Read<ReceiptAccessDto>(response);
        Assert.InRange(access.ExpiresAt - DateTimeOffset.UtcNow, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
        Assert.True(await fixture.Db(db => db.AuditLogs.AnyAsync(x => x.Action == "receipt.viewed" && x.ResourceId == receipt.Id.ToString() && x.ActorName == "Finance Tester")));
        foreach (var role in new[] { StaffRoles.Kitchen, StaffRoles.Support, StaffRoles.Manager })
            Assert.Equal(HttpStatusCode.Forbidden, (await (await fixture.Staff(role)).GetAsync($"/api/v1/payments/evidence/{receipt.Id}/access")).StatusCode);
    }

    [Fact]
    public async Task ApprovalNeedsAMatchingTransferOrAnExplicitSimulation()
    {
        var review = await Receipt(await s.Order());
        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(review.Id, new(true, "Looks fine"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(review.Id, new(true, null, "MOMO12345", 4000))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(review.Id, new(true, null, "simulated-1", 5000))).StatusCode);
        Assert.Equal("PaymentUnderReview", await Status(review.OrderId));
        var approved = await Read<PaymentReviewDto>(await Decide(review.Id, new(true, null, Simulated: true)));
        Assert.Equal(("Finance Tester", "Verified", "Paid"), (approved.ReviewedBy, approved.PaymentStatus, approved.OrderStatus));
        Assert.Equal(HttpStatusCode.Conflict, (await Decide(review.Id, new(false, "Changed my mind"))).StatusCode);
    }

    [Fact]
    public async Task OneTransferCannotSettleTwoPayments()
    {
        var reference = "MP" + Guid.NewGuid().ToString("N")[..12];
        var first = await Receipt(await s.Order());
        var second = await Receipt(await s.Order());
        var results = await Task.WhenAll(Decide(first.Id, new(true, null, reference, 5000)), Decide(second.Id, new(true, null, " " + reference.ToLowerInvariant(), 5000)));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(x => x.StatusCode).Order());
    }

    [Fact]
    public async Task ConcurrentDecisionsProduceOneOutcome()
    {
        var review = await Receipt(await s.Order());
        var results = await Task.WhenAll(Decide(review.Id, new(true, null, Simulated: true)), Decide(review.Id, new(false, "Blurred")));
        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict], results.Select(x => x.StatusCode).Order());
    }

    [Fact]
    public async Task ARejectedCustomerCanPayAgain()
    {
        var order = await s.Order();
        var review = await Receipt(order);
        Assert.Equal(HttpStatusCode.BadRequest, (await Decide(review.Id, new(false, null))).StatusCode);
        Assert.Equal("AwaitingPayment", (await Read<PaymentReviewDto>(await Decide(review.Id, new(false, "Amount is unreadable")))).OrderStatus);
        Assert.NotEqual(review.Id, (await Receipt(order)).Id);
    }

    [Fact]
    public async Task RepeatedAndReusedReceiptImagesAreRecognised()
    {
        var image = UniquePng();
        var first = await Receipt(await s.Order(), image);
        var repeat = await Upload(first.PaymentAttemptId, image);
        Assert.Equal(HttpStatusCode.OK, repeat.StatusCode);
        Assert.True((await Read<PaymentEvidenceDto>(repeat)).AlreadyReceived);
        var second = await Receipt(await s.Order(), image);
        Assert.True(Assert.Single(second.Receipts).DuplicateImage);
        (await Upload(second.PaymentAttemptId, UniquePng())).EnsureSuccessStatusCode();
        Assert.Equal(2, (await Pending()).Single(x => x.Id == second.Id).Receipts.Count);
    }

    [Fact]
    public async Task OnlyRealImagesAreAcceptedAsReceipts()
    {
        var payment = await Pay(await s.Order(), "BankTransfer");
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(payment.PaymentAttemptId, "%PDF-1.7 not an image"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.Bot.PostAsJsonAsync("/api/v1/payments/evidence", new { paymentAttemptId = payment.PaymentAttemptId, base64Image = "%%%" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload((await Pay(await s.Order())).PaymentAttemptId, UniquePng())).StatusCode);
    }

    [Fact]
    public async Task ReceiptsAreDeletedOnRequestAfterReviewAndAutomaticallyAfterRetention()
    {
        var first = await Receipt(await s.Order());
        var second = await Receipt(await s.Order());
        var path = $"/api/v1/payments/evidence/{first.Receipts[0].Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await finance.DeleteAsync(path)).StatusCode);
        await Decide(first.Id, new(true, null, Simulated: true));
        Assert.Equal(HttpStatusCode.NoContent, (await finance.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await finance.GetAsync(path + "/access")).StatusCode);

        await Decide(second.Id, new(false, "Wrong account"));
        fixture.Clock.Offset = TimeSpan.FromDays(91);
        while ((await fixture.Maintain()).RecordsCleaned > 0) { }
        fixture.Clock.Offset = TimeSpan.Zero;
        finance = await fixture.Staff(StaffRoles.Finance); // The old session was cleaned up too.
        Assert.True((await Read<PaymentReviewDto>(await finance.GetAsync($"/api/v1/payments/reviews/{second.Id}"))).Receipts[0].Deleted);
    }

    [Fact]
    public async Task AWhatsAppPhotoIsFetchedFromMetaOnlyAndAttachedToTheOpenPayment()
    {
        var customer = await s.Customer();
        var item = await s.Item();
        await s.Add(customer.Id, new(item.Id, 1, null));
        var order = await Read<OrderDto>(await s.Checkout(customer.Id));
        async Task<string> Send(string media, string? from = null)
        {
            using var scope = fixture.Factory.Services.CreateScope();
            return await scope.ServiceProvider.GetRequiredService<ReceiptInbox>().Receive(from ?? customer.WhatsAppId, media, default);
        }
        fixture.WhatsApp.Media["111"] = UniquePng();
        fixture.WhatsApp.Media["222"] = "not an image at all"u8.ToArray();
        Assert.Equal(ReceiptInbox.NoPendingPayment, await Send("111"));
        await Pay(order, "MoMo");
        Assert.Equal(ReceiptInbox.Rejected, await Send("222"));
        Assert.Equal(ReceiptInbox.Unavailable, await Send("999"));
        fixture.WhatsApp.FileHost = "evil.example.test";
        Assert.Equal(ReceiptInbox.Rejected, await Send("111"));
        Assert.DoesNotContain("evil.example.test", fixture.WhatsApp.Hosts);
        fixture.WhatsApp.FileHost = "lookaside.fbsbx.com";
        Assert.Equal(ReceiptInbox.Received, await Send("111"));
        Assert.Equal(ReceiptInbox.AlreadyReceived, await Send("111"));
        Assert.Equal("PaymentUnderReview", await Status(order.Id));
    }
}
