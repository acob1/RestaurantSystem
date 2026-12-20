using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Configuration;
using Restaurant.Application;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public sealed class CloudinaryService(IConfiguration config) : ICloudinaryService
{
    // Created on first upload so missing credentials never break unrelated payment operations.
    private readonly Lazy<Cloudinary> client = new(() =>
    {
        string Setting(string name) => config["Cloudinary:" + name] is { Length: > 0 } value ? value
            : throw new BusinessRuleException("Image storage is not configured.");
        return new Cloudinary(new Account(Setting("CloudName"), Setting("ApiKey"), Setting("ApiSecret")));
    });

    public async Task<CloudinaryUploadResult> UploadImageAsync(string base64Image, string folder, string? fileName = null, CancellationToken ct = default)
    {
        // Remove data URI prefix if present (e.g., "data:image/png;base64,")
        var base64Data = base64Image;
        if (base64Image.Contains(','))
        {
            base64Data = base64Image.Split(',')[1];
        }

        var bytes = Convert.FromBase64String(base64Data);
        using var stream = new MemoryStream(bytes);

        var uploadParams = new ImageUploadParams
        {
            File = new FileDescription(fileName ?? $"payment-{Guid.NewGuid()}", stream),
            Folder = folder,
            Transformation = new Transformation().Quality("auto").FetchFormat("auto")
        };

        var result = await client.Value.UploadAsync(uploadParams, ct);

        if (result.Error != null)
        {
            throw new BusinessRuleException("Image storage rejected the upload.");
        }

        return new CloudinaryUploadResult(result.PublicId, result.AssetId, result.SecureUrl.ToString());
    }
}
