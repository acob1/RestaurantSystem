using System.Security.Cryptography;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

/// <summary>An uploaded image whose type was established from its bytes, never from a file name or declared MIME type.</summary>
public sealed record ImageFile(byte[] Bytes, string Format, string Sha256)
{
    public const int MaxBytes = 5 * 1024 * 1024;

    public static ImageFile Read(byte[] bytes)
    {
        if (bytes.Length == 0) throw new BusinessRuleException("The image is empty.");
        if (bytes.Length > MaxBytes) throw new BusinessRuleException("Images must be 5 MB or smaller.");
        var format = Detect(bytes) ?? throw new BusinessRuleException("Only JPEG, PNG and WebP images are accepted.");
        return new(bytes, format, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    public static ImageFile FromBase64(string value)
    {
        var data = value.StartsWith("data:", StringComparison.Ordinal) && value.IndexOf(',') is > 0 and var comma ? value[(comma + 1)..] : value;
        if (data.Length > MaxBytes / 3 * 4 + 8) throw new BusinessRuleException("Images must be 5 MB or smaller.");
        var buffer = new byte[data.Length / 4 * 3 + 3];
        return Convert.TryFromBase64String(data, buffer, out var count) ? Read(buffer[..count]) : throw new BusinessRuleException("The image is not valid base64.");
    }

    private static string? Detect(ReadOnlySpan<byte> b) =>
        b.Length > 12 && b.StartsWith<byte>([0xFF, 0xD8, 0xFF]) ? "jpg"
        : b.Length > 12 && b.StartsWith<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]) ? "png"
        : b.Length > 12 && b.StartsWith("RIFF"u8) && b[8..].StartsWith("WEBP"u8) ? "webp" : null;
}
