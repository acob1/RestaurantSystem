namespace Restaurant.Application;

public sealed record StoredMedia(string PublicId, string AssetId, string DeliveryType, string? PublicUrl);

/// <summary>Image storage. Receipts are stored privately and can only be opened through a short-lived link.</summary>
public interface IMediaStorage
{
    Task<StoredMedia> StoreMenuImage(byte[] image, string format, CancellationToken ct);
    Task<StoredMedia> StoreReceipt(byte[] image, string format, CancellationToken ct);
    string CreateReceiptLink(string publicId, string format, string deliveryType, DateTimeOffset expiresAt);
    /// <summary>Succeeds when the file is gone, including when it was already gone.</summary>
    Task Delete(string publicId, string deliveryType, CancellationToken ct);
}
