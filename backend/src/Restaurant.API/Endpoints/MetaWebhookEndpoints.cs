using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Restaurant.Infrastructure;
using Restaurant.API.Security;

namespace Restaurant.API.Endpoints;

public static class MetaWebhookEndpoints
{
    private const int MaxBodyBytes = 256 * 1024;

    public static void MapMetaWebhook(this RouteGroupBuilder api)
    {
        // Anonymous because Meta cannot sign in; the verify token and raw-body signature are the authentication.
        var webhook = api.MapGroup("/webhooks/whatsapp").WithTags("Webhooks").AllowAnonymous().RequireRateLimiting(RateLimits.Webhook);
        webhook.MapGet("", Verify);
        webhook.MapPost("", Receive);
    }

    private static IResult Verify(HttpRequest request, IConfiguration config)
    {
        if (!config.GetValue<bool>("Meta:TestMode")) return Results.NotFound();
        var expected = config["Meta:VerifyToken"];
        var supplied = request.Query["hub.verify_token"].ToString();
        var challenge = request.Query["hub.challenge"].ToString();
        if (request.Query["hub.mode"] != "subscribe" ||
            !FixedTimeEquals(expected, supplied) ||
            challenge.Length is < 1 or > 256 || challenge.Any(char.IsControl))
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        return Results.Text(challenge, "text/plain", Encoding.UTF8, StatusCodes.Status200OK);
    }

    private static async Task<IResult> Receive(HttpRequest request, IConfiguration config,
        BusinessDbContext db, ILoggerFactory logs, CancellationToken cancellationToken)
    {
        // Meta only sees a status code, so every refusal is logged with its reason; no secrets, phone numbers shortened.
        var log = logs.CreateLogger("Restaurant.MetaWebhook");
        if (!config.GetValue<bool>("Meta:TestMode")) return Results.NotFound();
        var appSecret = config["Meta:AppSecret"];
        var expectedPhone = config["Meta:PhoneNumberId"];
        var allowedSender = config["Meta:AllowedTestRecipient"];
        if (string.IsNullOrWhiteSpace(appSecret) || string.IsNullOrWhiteSpace(expectedPhone) ||
            string.IsNullOrWhiteSpace(allowedSender))
        {
            log.LogError("WhatsApp message refused: Meta__AppSecret, Meta__PhoneNumberId or Meta__AllowedTestRecipient is not set.");
            return Results.StatusCode(503);
        }
        if (await RawBody.Read(request, MaxBodyBytes, cancellationToken) is not { } raw) return Results.StatusCode(413);
        if (!ValidSignature(appSecret, request.Headers["X-Hub-Signature-256"].ToString(), raw))
        {
            log.LogWarning("WhatsApp message refused: the signature does not match Meta__AppSecret. Check it equals the app's current App Secret.");
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        List<IncomingText> messages;
        try { messages = ParseTexts(raw, expectedPhone, allowedSender, log); }
        catch (RefusedMessage refused) { log.LogWarning("WhatsApp message refused: {Reason}", refused.Message); return Results.BadRequest(new { error = "invalid_meta_payload" }); }
        catch (JsonException) { log.LogWarning("WhatsApp message refused: the payload is not in Meta's format."); return Results.BadRequest(new { error = "invalid_meta_payload" }); }
        catch (InvalidOperationException) { log.LogWarning("WhatsApp message refused: the payload is not in Meta's format."); return Results.BadRequest(new { error = "invalid_meta_payload" }); }
        if (messages.Count > 10) return Results.StatusCode(413);

        var accepted = 0;
        foreach (var item in messages)
        {
            var entry = new MetaWebhookEvent(item.Id, item.PhoneNumberId, item.From, item.Text, item.MediaId);
            // The unique message ID is the durable deduplication boundary, including concurrent deliveries.
            accepted += await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "MetaWebhookEvents" ("Id", "MessageId", "PhoneNumberId", "SenderWaId", "Text", "MediaId", "ReceivedAt", "State")
                VALUES ({entry.Id}, {entry.MessageId}, {entry.PhoneNumberId}, {entry.SenderWaId}, {entry.Text}, {entry.MediaId}, {entry.ReceivedAt}, {entry.State})
                ON CONFLICT ("MessageId") DO NOTHING
                """, cancellationToken);
        }
        if (messages.Count > 0) log.LogInformation("WhatsApp messages received: {Accepted} new, {Duplicates} repeated.", accepted, messages.Count - accepted);
        return Results.Json(new { accepted, duplicates = messages.Count - accepted }, statusCode: 200);
    }

    private static bool FixedTimeEquals(string? expected, string supplied)
    {
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(supplied)) return false;
        var first = SHA256.HashData(Encoding.UTF8.GetBytes(expected));
        var second = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
        return CryptographicOperations.FixedTimeEquals(first, second);
    }

    private static bool ValidSignature(string secret, string header, byte[] body)
    {
        if (!header.StartsWith("sha256=", StringComparison.Ordinal) || header.Length != 71) return false;
        byte[] supplied;
        try { supplied = Convert.FromHexString(header.AsSpan(7)); }
        catch (FormatException) { return false; }
        var calculated = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), body);
        return CryptographicOperations.FixedTimeEquals(calculated, supplied);
    }

    private static List<IncomingText> ParseTexts(byte[] raw, string expectedPhone, string allowedSender, ILogger log)
    {
        using var doc = JsonDocument.Parse(raw);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("object", out var kind) || kind.GetString() != "whatsapp_business_account" ||
            !root.TryGetProperty("entry", out var entries) || entries.ValueKind != JsonValueKind.Array)
            throw new JsonException();
        var result = new List<IncomingText>();
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array)
                throw new JsonException();
            foreach (var change in changes.EnumerateArray())
            {
                if (change.ValueKind != JsonValueKind.Object || !change.TryGetProperty("field", out var field) || field.GetString() != "messages" ||
                    !change.TryGetProperty("value", out var value) || value.ValueKind != JsonValueKind.Object)
                    continue;
                if (!value.TryGetProperty("messages", out var messages))
                {
                    // Delivery status notification: Meta accepts a reply first and reports a failed delivery only here.
                    if (value.TryGetProperty("statuses", out var statuses) && statuses.ValueKind == JsonValueKind.Array) LogStatuses(statuses, log);
                    continue;
                }
                if (messages.ValueKind != JsonValueKind.Array || !value.TryGetProperty("metadata", out var metadata) ||
                    metadata.ValueKind != JsonValueKind.Object || !metadata.TryGetProperty("phone_number_id", out var phone))
                    throw new JsonException();
                var phoneId = phone.GetString();
                if (phoneId != expectedPhone)
                    throw new RefusedMessage($"it was sent to phone number ID {phoneId}, but Meta__PhoneNumberId is {expectedPhone}.");
                foreach (var message in messages.EnumerateArray())
                {
                    if (message.ValueKind != JsonValueKind.Object || !message.TryGetProperty("type", out var type)) throw new JsonException();
                    var isImage = type.GetString() == "image";
                    if (!isImage && type.GetString() != "text") continue; // Other message types have no side effect.
                    if (!message.TryGetProperty("id", out var idElement) || !message.TryGetProperty("from", out var fromElement) ||
                        !message.TryGetProperty(isImage ? "image" : "text", out var content) || content.ValueKind != JsonValueKind.Object) throw new JsonException();
                    string? text, mediaId = null;
                    if (isImage)
                    {
                        mediaId = content.TryGetProperty("id", out var media) ? media.GetString() : null;
                        if (mediaId is not { Length: > 0 and <= 100 } || !mediaId.All(char.IsAsciiDigit)) throw new JsonException();
                        text = content.TryGetProperty("caption", out var caption) && caption.GetString() is { } captionText && !string.IsNullOrWhiteSpace(captionText)
                            ? captionText.Length > 1000 ? captionText[..1000] : captionText : "[Photo]";
                    }
                    else text = content.TryGetProperty("body", out var bodyElement) ? bodyElement.GetString() : null;
                    var id = idElement.GetString(); var from = fromElement.GetString();
                    if (from != allowedSender)
                        throw new RefusedMessage($"it came from a number ending {Last4(from)}, but Meta__AllowedTestRecipient ends {Last4(allowedSender)}.");
                    if (id is null || !id.StartsWith("wamid.", StringComparison.Ordinal) || id.Length > 200 ||
                        from != allowedSender || text is null || text.Length is < 1 or > 1000 || string.IsNullOrWhiteSpace(text))
                        throw new JsonException();
                    result.Add(new IncomingText(id, phoneId!, from, text, mediaId));
                }
            }
        }
        return result;
    }

    private static void LogStatuses(JsonElement statuses, ILogger log)
    {
        foreach (var status in statuses.EnumerateArray().Take(10))
        {
            if (status.ValueKind != JsonValueKind.Object) continue;
            var state = Text(status, "status", 20);
            var to = Last4(Text(status, "recipient_id", 30));
            if (state != "failed")
            {
                log.LogInformation("WhatsApp reply {State} for the number ending {Recipient}.", state, to);
                continue;
            }
            var error = status.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Array && errors.GetArrayLength() > 0
                ? errors[0] : default;
            var details = error.ValueKind == JsonValueKind.Object && error.TryGetProperty("error_data", out var data) && data.ValueKind == JsonValueKind.Object
                ? Text(data, "details", 300) : null;
            log.LogWarning("WhatsApp reply to the number ending {Recipient} was not delivered: Meta error {Code} {Title}. {Details}",
                to, error.ValueKind == JsonValueKind.Object && error.TryGetProperty("code", out var code) ? code.ToString() : "(none)",
                error.ValueKind == JsonValueKind.Object ? Text(error, "title", 200) : null, details);
        }
    }

    private static string? Text(JsonElement element, string name, int max) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { } text
            ? text.Length > max ? text[..max] : text : null;

    private static string Last4(string? number) => number is { Length: >= 4 } ? number[^4..] : "(none)";

    /// <summary>A well-formed message this test setup must not accept; the reason is safe to log.</summary>
    private sealed class RefusedMessage(string reason) : JsonException(reason);

    private sealed record IncomingText(string Id, string PhoneNumberId, string From, string Text, string? MediaId);
}
