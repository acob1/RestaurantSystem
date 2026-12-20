using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Restaurant.Application;

namespace Restaurant.Infrastructure;

/// <summary>
/// Paystack in test mode only. Request, response and signature shapes follow Paystack's published OpenAPI file and code samples
/// (github.com/PaystackOSS/openapi and /doc-code-snippets).
/// </summary>
public sealed class PaystackGateway(HttpClient http, IConfiguration config) : IPaymentGateway
{
    private static readonly TimeSpan Tolerance = TimeSpan.FromMinutes(5);
    private string? Key => config["Paystack:SecretKey"] is { Length: > 20 } key && key.StartsWith("sk_test_", StringComparison.Ordinal) ? key : null;
    public bool IsConfigured => Key is not null;

    public bool IsAuthentic(byte[] body, string? signature, string? timestampedSignature, DateTimeOffset now)
    {
        // Newer endpoints sign "timestamp.body" with their own whsec_ secret; the original scheme signs the body with the API key.
        if (config["Paystack:WebhookSecret"] is { Length: >= 16 } secret && !string.IsNullOrEmpty(timestampedSignature))
            return MatchesTimestamped(body, timestampedSignature, secret, now);
        return Key is { } key && !string.IsNullOrEmpty(signature) && SameHex(HMACSHA512.HashData(Encoding.UTF8.GetBytes(key), body), signature);
    }

    private static bool MatchesTimestamped(byte[] body, string header, string secret, DateTimeOffset now)
    {
        string? time = null;
        var signatures = new List<string>();
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries))
        {
            if (part.StartsWith("t=", StringComparison.Ordinal)) { if (time is not null) return false; time = part[2..]; }
            else if (part.StartsWith("v1=", StringComparison.Ordinal) && part.IndexOf(':') is > 0 and var colon) signatures.Add(part[(colon + 1)..]);
        }
        if (time is null || !time.All(char.IsAsciiDigit) || !long.TryParse(time, out var seconds) ||
            Math.Abs(now.ToUnixTimeSeconds() - seconds) > Tolerance.TotalSeconds) return false;
        var expected = HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(time + ".").Concat(body).ToArray());
        return signatures.Any(x => SameHex(expected, x));
    }

    private static bool SameHex(byte[] expected, string hex) => hex.Length == 128 && hex.All(char.IsAsciiHexDigit) &&
        CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(hex));

    public async Task<GatewayCheckout> Start(string reference, string email, long amountMinor, string currency, CancellationToken ct)
    {
        var body = new Dictionary<string, object> { ["email"] = email, ["amount"] = amountMinor, ["currency"] = currency, ["reference"] = reference, ["channels"] = new[] { "card", "mobile_money" } };
        if (config["Paystack:CallbackUrl"] is { Length: > 0 } callback) body["callback_url"] = callback;
        var data = await Send(HttpMethod.Post, "/transaction/initialize", body, ct) ?? throw new GatewayException("Paystack returned no checkout.");
        // Customers are sent this link, so accept nothing but Paystack's own checkout host.
        var url = Text(data, "authorization_url");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.Host != "checkout.paystack.com" || Text(data, "reference") != reference)
            throw new GatewayException("Paystack returned an unexpected checkout link.");
        return new(url!);
    }

    public async Task<GatewayCharge?> FindCharge(string reference, CancellationToken ct) =>
        await Send(HttpMethod.Get, "/transaction/verify/" + Uri.EscapeDataString(reference), null, ct) is not { } x ? null
            : new(Text(x, "id") ?? "", Text(x, "status") ?? "", Text(x, "reference") ?? "", Number(x, "amount"), Text(x, "currency") ?? "", Text(x, "domain") ?? "");

    public async Task<GatewayRefund> StartRefund(string chargeReference, string refundReference, long amountMinor, CancellationToken ct) =>
        ToRefund(await Send(HttpMethod.Post, "/refund", new { transaction = chargeReference, amount = amountMinor, reference = refundReference }, ct)
            ?? throw new GatewayException("Paystack returned no refund."));

    public async Task<GatewayRefund?> FindRefund(string refundReference, CancellationToken ct)
    {
        var data = await Send(HttpMethod.Get, "/refund?reference=" + Uri.EscapeDataString(refundReference), null, ct);
        if (data is { ValueKind: JsonValueKind.Array } list) data = list.GetArrayLength() == 0 ? null : list[0];
        return data is { ValueKind: JsonValueKind.Object } refund ? ToRefund(refund) : null;
    }

    private static GatewayRefund ToRefund(JsonElement x) => new(Text(x, "id") ?? "", Text(x, "status") ?? "");

    private async Task<JsonElement?> Send(HttpMethod method, string path, object? body, CancellationToken ct)
    {
        if (Key is not { } key) throw new GatewayException("Paystack test mode is not configured.");
        using var request = new HttpRequestMessage(method, "https://api.paystack.co" + path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        try
        {
            using var response = await http.SendAsync(request, ct);
            if (method == HttpMethod.Get && response.StatusCode == HttpStatusCode.NotFound) return null;
            if (!response.IsSuccessStatusCode) throw new GatewayException($"Paystack answered {(int)response.StatusCode}.");
            var root = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return root.TryGetProperty("status", out var ok) && ok.ValueKind == JsonValueKind.True && root.TryGetProperty("data", out var data)
                ? data : throw new GatewayException("Paystack reported a failure.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new GatewayException($"Paystack could not be reached ({ex.GetType().Name}).");
        }
    }

    private static string? Text(JsonElement x, string name) => x.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.String or JsonValueKind.Number ? value.ToString() : null;
    private static long Number(JsonElement x, string name) => long.TryParse(Text(x, name), out var value) ? value : -1;
}
