using System.Security.Cryptography;
using CreditInsight.Infrastructure.EnableBanking;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;

namespace CreditInsight.Tests;

public sealed class EnableBankingJwtProviderTests
{
    [Fact]
    public void GetToken_CreatesExpectedClaimsAndRefreshesNearExpiry()
    {
        using var rsa = RSA.Create(2048);
        var clock = new TestTimeProvider(new DateTimeOffset(2026, 10, 23, 10, 0, 0, TimeSpan.Zero));
        var options = Options.Create(new EnableBankingOptions
        {
            ApplicationId = "application-id",
            PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem(),
            CallbackUrl = "https://localhost:7118/api/open-banking/callback"
        });

        using var provider = new EnableBankingJwtProvider(options, clock);
        var first = provider.GetToken();
        var firstToken = new JsonWebToken(first);

        Assert.Equal("application-id", firstToken.Kid);
        Assert.Equal("enablebanking.com", firstToken.Issuer);
        Assert.Contains("api.enablebanking.com", firstToken.Audiences);
        Assert.Equal(first, provider.GetToken());

        clock.Advance(TimeSpan.FromMinutes(56));
        Assert.NotEqual(first, provider.GetToken());
    }

    private sealed class TestTimeProvider(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
}
