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
