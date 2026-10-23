using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.EnableBanking;

public sealed class EnableBankingOptionsValidator : IValidateOptions<EnableBankingOptions>
{
    public ValidateOptionsResult Validate(string? name, EnableBankingOptions options)
    {
        var failures = new List<string>();

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUrl) || baseUrl.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add("EnableBanking:BaseUrl must be an absolute HTTPS URL.");
        }

        if (!Uri.TryCreate(options.CallbackUrl, UriKind.Absolute, out var callbackUrl) || callbackUrl.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add("EnableBanking:CallbackUrl must be an absolute HTTPS URL.");
        }

        if (string.IsNullOrWhiteSpace(options.PrivateKeyPath) == string.IsNullOrWhiteSpace(options.PrivateKeyPem))
        {
            failures.Add("EnableBanking: set exactly one of PrivateKeyPath or PrivateKeyPem.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
