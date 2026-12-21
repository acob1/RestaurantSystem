using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class CloudinaryStorage(IConfiguration config, ILogger<CloudinaryStorage> logger) : IMediaStorage
{
    // Created on first use so missing credentials never break unrelated operations.
    private readonly Lazy<Cloudinary> client = new(() =>
    {
        string Setting(string name) => config["Cloudinary:" + name] is { Length: > 0 } value ? value
            : throw new BusinessRuleException("Image storage is not configured.");
        var cloudinary = new Cloudinary(new Account(Setting("CloudName"), Setting("ApiKey"), Setting("ApiSecret"))) { Api = { Secure = true, Timeout = 30_000 } };
        // Accounts outside the default region use another address, and tests use a local stand-in.
        if (config["Cloudinary:ApiBaseAddress"] is { Length: > 0 } address)
            cloudinary.Api.ApiBaseAddress = Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.IsLoopback) ? address.TrimEnd('/')
                : throw new InvalidOperationException("Cloudinary:ApiBaseAddress must use HTTPS.");
        return cloudinary;
    });

    public Task<StoredMedia> StoreMenuImage(byte[] image, string format, CancellationToken ct) => Upload(image, format, "menu-images", "upload", ct);
    public Task<StoredMedia> StoreReceipt(byte[] image, string format, CancellationToken ct) => Upload(image, format, "payment-evidence", "authenticated", ct);

    public string CreateReceiptLink(string publicId, string format, string deliveryType, DateTimeOffset expiresAt) =>
        client.Value.DownloadPrivate(publicId, attachment: false, format: format, type: deliveryType, expiresAt: expiresAt.ToUnixTimeSeconds());

    public async Task Delete(string publicId, string deliveryType, CancellationToken ct)
    {
        var result = await client.Value.DestroyAsync(new DeletionParams(publicId) { Type = deliveryType, Invalidate = true });
        if (result.Result is not ("ok" or "not found"))
        {
            logger.LogWarning("Image deletion failed with status {Status}.", result.StatusCode);
            throw new BusinessRuleException("Image storage could not delete the file. Try again later.");
        }
    }

    private async Task<StoredMedia> Upload(byte[] image, string format, string folder, string type, CancellationToken ct)
    {
        using var stream = new MemoryStream(image);
        var result = await client.Value.UploadAsync(new ImageUploadParams
        {
            File = new FileDescription($"{Guid.NewGuid():N}.{format}", stream), PublicId = $"{folder}/{Guid.NewGuid():N}", Type = type, Overwrite = false
        }, ct);
        if (result.Error is not null)
        {
            logger.LogWarning("Image upload failed with status {Status}.", result.StatusCode);
            throw new BusinessRuleException("Image storage rejected the upload. Try again later.");
        }
        // Fail closed if the account ever ignores the private delivery type requested for receipts.
        if (type == "authenticated" && result.Type != "authenticated")
        {
            await Delete(result.PublicId, result.Type, ct);
            throw new BusinessRuleException("Image storage does not support private receipts on this account.");
        }
        return new StoredMedia(result.PublicId, result.AssetId, type, type == "upload" ? result.SecureUrl.ToString() : null);
    }
}
