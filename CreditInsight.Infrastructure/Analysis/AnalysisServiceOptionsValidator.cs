using Microsoft.Extensions.Options;

namespace CreditInsight.Infrastructure.Analysis;

public sealed class AnalysisServiceOptionsValidator : IValidateOptions<AnalysisServiceOptions>
{
    public ValidateOptionsResult Validate(string? name, AnalysisServiceOptions options) =>
        Uri.TryCreate(options.Address, UriKind.Absolute, out var address) &&
        (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("AnalysisService:Address must be an absolute HTTP or HTTPS URL.");
}
