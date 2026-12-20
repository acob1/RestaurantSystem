using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Restaurant.Domain;

namespace Restaurant.Infrastructure;

public interface IWhatsAppMedia { Task<byte[]> Download(string mediaId, CancellationToken ct); }

/// <summary>Fetches a customer's photo from Meta. The access token is only ever sent to Meta's own hosts.</summary>
public sealed class WhatsAppMedia(HttpClient http, IConfiguration config) : IWhatsAppMedia
{
    public async Task<byte[]> Download(string mediaId, CancellationToken ct)
    {
        if (config["Meta:AccessToken"] is not { Length: > 20 } token || config["Meta:GraphVersion"] is not { Length: > 1 } version)
            throw new InvalidOperationException("WhatsApp media access is not configured.");
        if (mediaId.Length is 0 or > 100 || !mediaId.All(char.IsAsciiDigit)) throw new BusinessRuleException("The photo reference is invalid.");

        using var lookup = await Send($"https://graph.facebook.com/{version}/{mediaId}", token, ct);
        var details = await lookup.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (details.TryGetProperty("file_size", out var size) && size.TryGetInt64(out var bytes) && bytes > ImageFile.MaxBytes)
            throw new BusinessRuleException("Images must be 5 MB or smaller.");
        if (!Uri.TryCreate(details.GetProperty("url").GetString(), UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps ||
            !url.Host.EndsWith(".fbsbx.com", StringComparison.Ordinal))
            throw new BusinessRuleException("The photo is not stored on a trusted WhatsApp host.");

        using var file = await Send(url.ToString(), token, ct);
        await using var stream = await file.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int count;
        while ((count = await stream.ReadAsync(chunk, ct)) > 0)
        {
            // Enforced while reading, because the declared size is only a claim.
            if (buffer.Length + count > ImageFile.MaxBytes) throw new BusinessRuleException("Images must be 5 MB or smaller.");
            buffer.Write(chunk, 0, count);
        }
        return buffer.ToArray();
    }

    private async Task<HttpResponseMessage> Send(string url, string token, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.ParseAdd("restaurant-api/1.0");
        var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        return response.EnsureSuccessStatusCode();
    }
}
