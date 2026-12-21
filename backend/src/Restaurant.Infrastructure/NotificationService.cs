using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

/// <summary>Writes the messages for saved events and hands them to n8n, which only delivers text it is given.</summary>
public sealed class NotificationService(BusinessDbContext db, HttpClient http, IConfiguration config, IHostEnvironment environment, TimeProvider time, ILogger<NotificationService> logger)
{
    private const int Batch = 20, MaxAttempts = 5;

    public async Task<int> Run(CancellationToken ct) { await Prepare(ct); return await Deliver(ct); }

    private async Task Prepare(CancellationToken ct)
    {
        foreach (var item in await db.OutboxEvents.Where(x => x.ProcessedAt == null).OrderBy(x => x.CreatedAt).Take(Batch).ToListAsync(ct))
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            if (await db.OutboxEvents.Where(x => x.Id == item.Id && x.ProcessedAt == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProcessedAt, time.GetUtcNow()), ct) == 1)
            {
                var order = item.OrderId is null ? null : await db.Orders.AsNoTracking().Include(x => x.Items).SingleOrDefaultAsync(x => x.Id == item.OrderId, ct);
                var pickup = (await db.CurrentSettings(ct)).PickupAddress;
                if (Endpoint(DeliveryAudience.Customer) is not null && CustomerText(item, order, pickup) is { } customerText)
                    db.NotificationDeliveries.Add(new(item.Id, item.CustomerId, DeliveryAudience.Customer, item.Type, customerText));
                if (Endpoint(DeliveryAudience.Staff) is not null && StaffText(item, order) is { } staffText)
                    db.NotificationDeliveries.Add(new(item.Id, null, DeliveryAudience.Staff, item.Type, staffText));
                await db.SaveChangesAsync(ct);
            }
            await tx.CommitAsync(ct);
        }
        db.ChangeTracker.Clear();
    }

    private static string? CustomerText(OutboxEvent item, Order? order, string pickup) => order is null ? null : item.Type switch
    {
        "order.Paid" => $"Payment confirmed for {order.OrderNumber}. Thank you! The kitchen has your order.",
        "payment.rejected" => $"We could not confirm your payment for {order.OrderNumber}: {item.Detail}\nPlease tell us how you would like to pay to try again, or ask for a person.",
        "order.Preparing" => $"We are preparing {order.OrderNumber} now.",
        "order.Ready" => order.Fulfillment == FulfillmentType.Pickup ? $"{order.OrderNumber} is ready. Please collect it at {pickup}." : $"{order.OrderNumber} is ready and will leave for you soon.",
        "order.OutForDelivery" => $"{order.OrderNumber} is on its way to you.",
        "order.Completed" => $"{order.OrderNumber} is complete. Enjoy your meal!",
        "order.Cancelled" => $"{order.OrderNumber} was cancelled.{(order.PaidAt is null ? "" : " Staff will contact you about your refund.")}",
        "order.Expired" => $"{order.OrderNumber} expired because we did not receive a payment in time. You are welcome to order again.",
        "order.Refunded" => $"Your payment for {order.OrderNumber} was refunded.",
        _ => null
    };

    // Staff alerts carry no customer names, numbers or addresses. Those stay in the dashboard.
    private static string? StaffText(OutboxEvent item, Order? order) => item.Type switch
    {
        "order.Paid" when order is not null => $"New paid order {order.OrderNumber} ({order.Fulfillment}):\n" +
            string.Join("\n", order.Items.Take(20).Select(x => $"{x.Quantity} × {x.Name}{(x.Options is null ? "" : $" ({x.Options})")}")),
        "order.PaymentUnderReview" when order is not null => $"Payment to review for {order.OrderNumber}: GHS {order.TotalMinor / 100m:0.00}. Open Payments in the dashboard.",
        "order.Cancelled" when order?.PaidAt is not null => $"Paid order {order.OrderNumber} was cancelled. A refund is due.",
        "conversation.handoff" => "A customer is waiting for a person. Open Customers in the dashboard.",
        _ => null
    };

    private async Task<int> Deliver(CancellationToken ct)
    {
        var now = time.GetUtcNow();
        // A crash while sending leaves no answer, so the outcome is unknown rather than failed.
        await db.NotificationDeliveries.Where(x => x.State == DeliveryState.Sending && x.NextAttemptAt < now)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, DeliveryState.Uncertain).SetProperty(x => x.LastError, "The service stopped while sending."), ct);
        var due = await db.NotificationDeliveries.AsNoTracking().Where(x => x.State == DeliveryState.Pending && x.NextAttemptAt <= now).OrderBy(x => x.CreatedAt).Take(Batch).ToListAsync(ct);
        var sent = 0;
        bool? ready = null;
        foreach (var item in due)
        {
            var customer = item.CustomerId is null ? null : await db.Customers.AsNoTracking().SingleAsync(x => x.Id == item.CustomerId, ct);
            var skip = item.CreatedAt < now.AddHours(-6) ? "The news was too old to send."
                : item.Audience == DeliveryAudience.Customer && (customer is null || customer.LastActiveAt is null || customer.LastActiveAt < now.AddHours(-24)) ? "WhatsApp allows ordinary replies only within 24 hours of the customer's last message." : null;
            if (skip is not null) { await Finish(item.Id, DeliveryState.Pending, DeliveryState.Skipped, skip, null, ct); continue; }
            if (Endpoint(item.Audience) is not { } url) continue;
            // Waking a sleeping n8n first keeps a cold start from turning into an uncertain send.
            ready ??= await IsReady(url, ct);
            if (ready == false) break;

            // The lease is longer than the request timeout, so a live attempt is never taken for a crashed one.
            if (await db.NotificationDeliveries.Where(x => x.Id == item.Id && x.State == DeliveryState.Pending && x.Attempts == item.Attempts)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.State, DeliveryState.Sending).SetProperty(x => x.Attempts, x => x.Attempts + 1).SetProperty(x => x.NextAttemptAt, now.AddMinutes(3)), ct) != 1) continue;
            var (state, error, messageId) = await Send(url, item, customer?.WhatsAppId, ct);
            if (state == DeliveryState.Pending && item.Attempts + 1 >= MaxAttempts) state = DeliveryState.Dead;
            await Finish(item.Id, DeliveryState.Sending, state, error, messageId, ct);
            if (state == DeliveryState.Sent) sent++;
            else if (state == DeliveryState.Pending)
                await db.NotificationDeliveries.Where(x => x.Id == item.Id).ExecuteUpdateAsync(s => s.SetProperty(x => x.NextAttemptAt, now.AddMinutes(Math.Pow(2, item.Attempts))), ct);
        }
        return sent;
    }

    private Task<int> Finish(Guid id, DeliveryState from, DeliveryState to, string? error, string? messageId, CancellationToken ct) =>
        db.NotificationDeliveries.Where(x => x.Id == id && x.State == from).ExecuteUpdateAsync(s => s.SetProperty(x => x.State, to).SetProperty(x => x.LastError, error)
            .SetProperty(x => x.ExternalMessageId, messageId).SetProperty(x => x.SentAt, to == DeliveryState.Sent ? time.GetUtcNow() : null), ct);

    private async Task<(DeliveryState, string?, string?)> Send(Uri url, NotificationDelivery item, string? to, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(new { deliveryId = item.Id, topic = item.Topic, to, text = item.Text }) };
            request.Headers.TryAddWithoutValidation("X-Restaurant-Meta-Bridge-Token", config["Automation:MetaBridgeToken"]);
            using var response = await http.SendAsync(request, ct);
            // The workflow was never entered: not published, or our credential is wrong.
            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return (DeliveryState.Pending, $"n8n refused the request ({(int)response.StatusCode}).", null);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            string? Text(string name) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
            if (Text("deliveryId") != item.Id.ToString()) return (DeliveryState.Uncertain, "n8n gave an unexpected answer.", null);
            return Text("result") switch
            {
                "sent" => (DeliveryState.Sent, null, Text("outboundMessageId")),
                // Meta answered and refused, so nothing reached the customer and another try is safe.
                "refused" => (DeliveryState.Pending, Text("error") is { Length: <= 100 } error ? error : "Meta refused the message.", null),
                "invalid" => (DeliveryState.Dead, "The n8n workflow does not allow this recipient or message.", null),
                _ => (DeliveryState.Uncertain, "Meta did not confirm the message.", null)
            };
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError is HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError or HttpRequestError.SecureConnectionError)
        {
            return (DeliveryState.Pending, "n8n could not be reached.", null);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning("Notification {DeliveryId} has an uncertain outcome ({Type}).", item.Id, ex.GetType().Name);
            return (DeliveryState.Uncertain, "No answer arrived from n8n.", null);
        }
    }

    private async Task<bool> IsReady(Uri url, CancellationToken ct)
    {
        try { using var response = await http.GetAsync(new Uri(url, "/healthz/readiness"), ct); return response.IsSuccessStatusCode; }
        catch (Exception) when (!ct.IsCancellationRequested) { return false; }
    }

    private Uri? Endpoint(DeliveryAudience audience)
    {
        var value = config[audience == DeliveryAudience.Customer ? "Automation:NotificationsUrl" : "Automation:StaffAlertsUrl"];
        if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(config["Automation:MetaBridgeToken"])) return null;
        return Uri.TryCreate(value, UriKind.Absolute, out var url) && (url.Scheme == Uri.UriSchemeHttps || environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            ? url : throw new InvalidOperationException("Automation webhook URLs must be absolute HTTPS URLs outside local testing.");
    }
}
