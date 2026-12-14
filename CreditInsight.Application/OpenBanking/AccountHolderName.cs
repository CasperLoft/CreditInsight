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

    /// <summary>
    /// The first name to greet the holder by: the first word of the first holder name, with all-capital or
    /// all-lowercase names written with an initial capital ("MIKKEL HANSEN" gives "Mikkel"). Null when there is no
    /// name or the first word does not look like a name, so a greeting can leave it out rather than look odd.
    /// </summary>
    public static string? FirstName(string? holderName)
    {
        var firstHolder = holderName?.Split(',', 2)[0];
        var word = firstHolder?.Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        if (word is null || word.Length < 2 || word.Length > 40 ||
            !word.All(c => char.IsLetter(c) || c is '-' or '\'') || !char.IsLetter(word[0]))
        {
            return null;
        }

        if (word.Any(char.IsUpper) && word.Any(char.IsLower))
        {
            return word;
        }

        // Each part of a double name gets its capital: "ANNE-SOFIE" gives "Anne-Sofie".
        return string.Join('-', word.Split('-').Select(part =>
            part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
    }
}
