using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Restaurant.Infrastructure;

namespace Restaurant.IntegrationTests;

public sealed class PaystackSignatureTests
{
    private const string Secret = "whsec_0123456789abcdef";
    private static readonly byte[] Body = "{\"event\":\"charge.success\"}"u8.ToArray();
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
    private static PaystackGateway Gateway(string key = "sk_test_0123456789abcdef") => new(new HttpClient(), new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Paystack:SecretKey"] = key, ["Paystack:WebhookSecret"] = Secret }).Build());
    private static string Header(long time, string secret = Secret) =>
        $"t={time},v1=k1:{Convert.ToHexStringLower(HMACSHA512.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{time}.").Concat(Body).ToArray()))}";

    [Fact]
    public void TimestampedSignaturesMustBeRecentCorrectAndUnambiguous()
    {
        var time = Now.ToUnixTimeSeconds();
        var gateway = Gateway();
        Assert.True(gateway.IsAuthentic(Body, null, Header(time), Now));
        Assert.True(gateway.IsAuthentic(Body, null, Header(time, "whsec_old_key_00000") + "," + Header(time).Split(',')[1], Now)); // key rotation
        Assert.False(gateway.IsAuthentic(Body, null, Header(time - 301), Now));
        Assert.False(gateway.IsAuthentic(Body, null, Header(time, "whsec_wrong_secret_1"), Now));
        Assert.False(gateway.IsAuthentic(Body, null, $"t={time}," + Header(time), Now));
        Assert.False(gateway.IsAuthentic([.. Body, 32], null, Header(time), Now));
    }

    [Theory]
    [InlineData("sk_live_0123456789abcdef")]
    [InlineData("pk_test_0123456789abcdef")]
    [InlineData("")]
    public void OnlyTestSecretKeysAreEverUsed(string key)
    {
        var gateway = Gateway(key);
        Assert.False(gateway.IsConfigured);
        Assert.False(gateway.IsAuthentic(Body, Convert.ToHexString(HMACSHA512.HashData(Encoding.UTF8.GetBytes(key), Body)), null, Now));
    }
}
