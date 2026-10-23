using System.Security.Cryptography;
using CreditInsight.Application.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace CreditInsight.Infrastructure.EnableBanking;

public sealed class EnableBankingJwtProvider : IEnableBankingJwtProvider, IDisposable
{
    private const string Issuer = "enablebanking.com";
    private const string Audience = "api.enablebanking.com";
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

    private readonly EnableBankingOptions _options;
    private readonly TimeProvider _clock;
    private readonly RSA _rsa;
    private readonly SigningCredentials _credentials;
    private readonly JsonWebTokenHandler _handler = new();
    private readonly Lock _gate = new();

    private string? _token;
    private DateTimeOffset _expiresAt;

    public EnableBankingJwtProvider(IOptions<EnableBankingOptions> options, TimeProvider clock)
    {
        _options = options.Value;
        _clock = clock;

        var pem = !string.IsNullOrWhiteSpace(_options.PrivateKeyPem)
            ? _options.PrivateKeyPem
            : !string.IsNullOrWhiteSpace(_options.PrivateKeyPath)
                ? File.ReadAllText(_options.PrivateKeyPath)
                : throw new InvalidOperationException(
                    $"{EnableBankingOptions.SectionName}: set either PrivateKeyPath or PrivateKeyPem.");

        _rsa = RSA.Create();
        _rsa.ImportFromPem(pem);

        // Enable Banking identifies the application by the "kid" header.
        _credentials = new SigningCredentials(
            new RsaSecurityKey(_rsa) { KeyId = _options.ApplicationId },
            SecurityAlgorithms.RsaSha256)
        {
            CryptoProviderFactory = new CryptoProviderFactory { CacheSignatureProviders = false }
        };
    }

    public string GetToken()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            if (_token is null || now >= _expiresAt - RefreshMargin)
            {
                var expires = now.AddMinutes(_options.TokenLifetimeMinutes);
                _token = _handler.CreateToken(new SecurityTokenDescriptor
                {
                    Issuer = Issuer,
                    Audience = Audience,
                    IssuedAt = now.UtcDateTime,
                    Expires = expires.UtcDateTime,
                    SigningCredentials = _credentials,
                    AdditionalHeaderClaims = new Dictionary<string, object> { ["typ"] = "JWT" }
                });
                _expiresAt = expires;
            }

            return _token;
        }
    }

    public void Dispose() => _rsa.Dispose();
}
