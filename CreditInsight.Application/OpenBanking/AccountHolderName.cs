using System.Text.Json;

namespace CreditInsight.Application.OpenBanking;

/// <summary>
/// Reads the account holder name from an Enable Banking session: the distinct <c>name</c> of each authorized account,
/// joined in account order, or null when no account has one or the session is not valid JSON.
/// </summary>
public static class AccountHolderName
{
    public const int MaxLength = 200;

    public static string? FromSession(string rawSessionJson)
    {
        try
        {
            using var session = JsonDocument.Parse(rawSessionJson);
            if (session.RootElement.ValueKind != JsonValueKind.Object ||
                !session.RootElement.TryGetProperty("accounts", out var accounts) ||
                accounts.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var names = accounts.EnumerateArray()
                .Where(account => account.ValueKind == JsonValueKind.Object &&
                                  account.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                .Select(account => account.GetProperty("name").GetString()!.Trim())
                .Where(name => name.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (names.Count == 0)
            {
                return null;
            }

            var joined = string.Join(", ", names);
            return joined.Length <= MaxLength ? joined : joined[..(MaxLength - 1)] + "…";
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
