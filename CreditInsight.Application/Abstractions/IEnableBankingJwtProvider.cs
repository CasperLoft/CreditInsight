namespace CreditInsight.Application.Abstractions;

public interface IEnableBankingJwtProvider
{
    /// <summary>Returns a signed JWT for the Enable Banking API (cached until shortly before expiry).</summary>
    string GetToken();
}
