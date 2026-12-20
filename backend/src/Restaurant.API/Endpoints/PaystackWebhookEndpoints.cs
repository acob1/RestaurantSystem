using System.Security.Cryptography;
using System.Text.Json;
using Restaurant.API.Security;
using Restaurant.Application;
using Restaurant.Domain;
using Restaurant.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Restaurant.API.Endpoints;

public static class RawBody
{
    /// <summary>The exact bytes received, or null when the body is larger than allowed. Signatures cover bytes, not parsed JSON.</summary>
    public static async Task<byte[]?> Read(HttpRequest request, int limit, CancellationToken ct)
    {
        if (request.ContentLength > limit) return null;
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int count;
        while ((count = await request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + count > limit) return null;
            buffer.Write(chunk, 0, count);
        }
        return buffer.ToArray();
    }
}

public static class PaystackWebhookEndpoints
{
    public static void MapPaystackWebhook(this RouteGroupBuilder api) =>
        api.MapPost("/webhooks/paystack", Receive).WithTags("Webhooks").AllowAnonymous().RequireRateLimiting(RateLimits.Webhook);

    /// <summary>Records that Paystack has news. The payment itself only changes after asking Paystack directly.</summary>
    private static async Task<IResult> Receive(HttpRequest request, IPaymentGateway gateway, BusinessDbContext db, TimeProvider time,
        MaintenanceSignal signal, CancellationToken ct)
    {
        if (!gateway.IsConfigured) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        if (await RawBody.Read(request, 256 * 1024, ct) is not { } raw) return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
        if (!gateway.IsAuthentic(raw, request.Headers["x-paystack-signature"], request.Headers["paystack-signature"], time.GetUtcNow()))
            return Results.StatusCode(StatusCodes.Status401Unauthorized);

        string type, reference;
        try
        {
            using var document = JsonDocument.Parse(raw);
            var data = document.RootElement.GetProperty("data");
            type = document.RootElement.GetProperty("event").GetString() ?? "";
            var isRefund = type.StartsWith("refund.", StringComparison.Ordinal);
            if (!isRefund && type is not ("charge.success" or "charge.failed")) return Results.Ok(new { accepted = false });
            reference = data.GetProperty(isRefund ? "transaction_reference" : "reference").GetString() ?? "";
            if (type.Length > 60 || reference.Length is 0 or > 100) return Results.BadRequest(new { error = "invalid_paystack_payload" });
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { return Results.BadRequest(new { error = "invalid_paystack_payload" }); }

        var entry = new WebhookEvent("paystack", Convert.ToHexString(SHA256.HashData(raw)), type, reference);
        var accepted = await db.Database.ExecuteSqlAsync($"""
            INSERT INTO "WebhookEvents" ("Id", "Source", "EventKey", "Type", "Reference", "State", "Attempts", "ReceivedAt", "NextAttemptAt")
            VALUES ({entry.Id}, {entry.Source}, {entry.EventKey}, {entry.Type}, {entry.Reference}, {entry.State}, 0, {entry.ReceivedAt}, {entry.NextAttemptAt})
            ON CONFLICT ("Source", "EventKey") DO NOTHING
            """, ct) == 1;
        signal.Wake();
        return Results.Ok(new { accepted });
    }
}
