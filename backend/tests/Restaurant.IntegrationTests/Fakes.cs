using System.Collections.Concurrent;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.IntegrationTests;

/// <summary>Stands in for Cloudinary and records how each file was stored.</summary>
public sealed class FakeStorage : IMediaStorage
{
    public ConcurrentDictionary<string, string> Files { get; } = new();
    public bool FailDeletes { get; set; }
    private StoredMedia Store(string type)
    {
        var id = Guid.NewGuid().ToString("N");
        Files[id] = type;
        return new(id, "asset-" + id, type, type == "upload" ? $"https://images.example.test/{id}" : null);
    }
    public Task<StoredMedia> StoreMenuImage(byte[] image, string format, CancellationToken ct) => Task.FromResult(Store("upload"));
    public Task<StoredMedia> StoreReceipt(byte[] image, string format, CancellationToken ct) => Task.FromResult(Store("authenticated"));
    public string CreateReceiptLink(string publicId, string format, string deliveryType, DateTimeOffset expiresAt) =>
        $"https://private.example.test/{publicId}?expires={expiresAt.ToUnixTimeSeconds()}";
    public Task Delete(string publicId, string deliveryType, CancellationToken ct)
    {
        if (FailDeletes) throw new BusinessRuleException("Storage is down.");
        Files.TryRemove(publicId, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Real time plus an offset, so opening hours and expiry are testable without waiting.</summary>
public sealed class TestClock : TimeProvider
{
    public TimeSpan Offset { get; set; }
    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Offset;
}

/// <summary>Answers like api.paystack.co, using the response shapes Paystack publishes.</summary>
public sealed class FakePaystack : HttpMessageHandler
{
    public const string Key = "sk_test_0123456789abcdef0123456789abcdef";
    private sealed record Charge(string Status, long Amount, string Currency, string Domain, long Id);
    private readonly ConcurrentDictionary<string, Charge> charges = new();
    private readonly ConcurrentDictionary<string, string> refunds = new();
    private long nextId = 1000;
    public bool Down { get; set; }
    public bool LoseRefundAnswers { get; set; }
    public int Checkouts { get; private set; }
    public string NextRefundStatus { get; set; } = "pending";

    public long Pay(string reference, long amount, string status = "success", string currency = "GHS", string domain = "test")
    {
        var id = Interlocked.Increment(ref nextId);
        charges[reference] = new(status, amount, currency, domain, id);
        return id;
    }
    public void FinishRefunds(string status) { foreach (var key in refunds.Keys) refunds[key] = status; }
    public int RefundCount => refunds.Count;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("offline");
        Assert.Equal("api.paystack.co", request.RequestUri!.Host);
        Assert.Equal(Key, request.Headers.Authorization!.Parameter);
        static HttpResponseMessage Ok(object data) => new(System.Net.HttpStatusCode.OK) { Content = System.Net.Http.Json.JsonContent.Create(new { status = true, message = "ok", data }) };
        var path = request.RequestUri.AbsolutePath;
        var body = request.Content is null ? default : System.Text.Json.JsonDocument.Parse(await request.Content.ReadAsStringAsync(ct)).RootElement;
        if (path == "/transaction/initialize")
        {
            Checkouts++;
            var reference = body.GetProperty("reference").GetString()!;
            Assert.Equal("GHS", body.GetProperty("currency").GetString());
            charges[reference] = new("abandoned", body.GetProperty("amount").GetInt64(), "GHS", "test", Interlocked.Increment(ref nextId));
            return Ok(new { authorization_url = "https://checkout.paystack.com/" + reference, access_code = "abc", reference });
        }
        if (path.StartsWith("/transaction/verify/"))
        {
            var reference = path["/transaction/verify/".Length..];
            return charges.TryGetValue(reference, out var c)
                ? Ok(new { id = c.Id, domain = c.Domain, status = c.Status, reference, amount = c.Amount, currency = c.Currency })
                : new(System.Net.HttpStatusCode.NotFound);
        }
        if (path == "/refund" && request.Method == HttpMethod.Post)
        {
            var reference = body.GetProperty("reference").GetString()!;
            refunds[reference] = NextRefundStatus;
            if (LoseRefundAnswers) throw new TaskCanceledException("timeout");
            return Ok(new { id = 77, status = NextRefundStatus, reference });
        }
        if (path == "/refund")
        {
            var reference = request.RequestUri.Query.Split('=')[1];
            return Ok(refunds.TryGetValue(reference, out var status) ? new[] { new { id = 77, status } } : Array.Empty<object>());
        }
        throw new InvalidOperationException(path);
    }
}

/// <summary>Answers like Meta's media endpoints and checks where the access token is sent.</summary>
public sealed class FakeWhatsApp : HttpMessageHandler
{
    public const string Token = "integration-test-access-token";
    public ConcurrentDictionary<string, byte[]> Media { get; } = new();
    public string FileHost { get; set; } = "lookaside.fbsbx.com";
    public bool Down { get; set; }
    public ConcurrentBag<string> Hosts { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (Down) throw new HttpRequestException("offline");
        Assert.Equal(Token, request.Headers.Authorization!.Parameter);
        var uri = request.RequestUri!;
        Hosts.Add(uri.Host);
        var id = uri.Segments[^1];
        if (!Media.TryGetValue(id, out var bytes)) return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
        return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
        {
            Content = uri.Host == "graph.facebook.com"
                ? System.Net.Http.Json.JsonContent.Create(new { url = $"https://{FileHost}/whatsapp_business/{id}", mime_type = "image/png", file_size = bytes.Length })
                : new ByteArrayContent(bytes)
        });
    }
}

/// <summary>Answers like the notification workflows and records what they were asked to send.</summary>
public sealed class FakeN8n : HttpMessageHandler
{
    public const string Token = "integration-bridge-token";
    public ConcurrentQueue<(string Path, Guid DeliveryId, string? To, string Text)> Sent { get; } = new();
    public bool Ready { get; set; } = true;
    /// <summary>sent, refused, invalid, unknown, timeout, offline or unpublished.</summary>
    public string Mode { get; set; } = "sent";
    public void Reset() { Sent.Clear(); Ready = true; Mode = "sent"; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        if (request.RequestUri!.AbsolutePath == "/healthz/readiness") return new(Ready ? System.Net.HttpStatusCode.OK : System.Net.HttpStatusCode.ServiceUnavailable);
        Assert.Equal(Token, request.Headers.GetValues("X-Restaurant-Meta-Bridge-Token").Single());
        var body = System.Text.Json.JsonDocument.Parse(await request.Content!.ReadAsStringAsync(ct)).RootElement;
        var id = body.GetProperty("deliveryId").GetGuid();
        if (Mode == "offline") throw new HttpRequestException(HttpRequestError.ConnectionError, "refused");
        if (Mode == "unpublished") return new(System.Net.HttpStatusCode.NotFound);
        Sent.Enqueue((request.RequestUri.AbsolutePath, id, body.GetProperty("to").GetString(), body.GetProperty("text").GetString()!));
        if (Mode == "timeout") throw new TaskCanceledException();
        return new(System.Net.HttpStatusCode.OK) { Content = System.Net.Http.Json.JsonContent.Create(new { deliveryId = id, result = Mode, outboundMessageId = "wamid.out" }) };
    }
}
