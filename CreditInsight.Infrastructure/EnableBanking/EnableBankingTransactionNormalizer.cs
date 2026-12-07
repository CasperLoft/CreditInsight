using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.OpenBanking;
using CreditInsight.Application.Transactions;
using CreditInsight.Infrastructure.Persistence;
using Microsoft.Extensions.Logging;

namespace CreditInsight.Infrastructure.EnableBanking;

/// <summary>
/// Parses the Enable Banking transaction pages of one stored analysis input into <see cref="Transaction"/>s.
/// Pages are read in stored order. Invalid input fails as a whole, and duplicates across pages are logged, not
/// dropped.
/// </summary>
public sealed class EnableBankingTransactionNormalizer(ILogger<EnableBankingTransactionNormalizer> logger)
    : ITransactionNormalizer
{
    // ISO 4217 currencies that do not have two minor-unit digits.
    private static readonly Dictionary<string, int> MinorUnitDigits = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BIF"] = 0, ["CLP"] = 0, ["DJF"] = 0, ["GNF"] = 0, ["ISK"] = 0, ["JPY"] = 0, ["KMF"] = 0, ["KRW"] = 0,
        ["PYG"] = 0, ["RWF"] = 0, ["UGX"] = 0, ["VND"] = 0, ["VUV"] = 0, ["XAF"] = 0, ["XOF"] = 0, ["XPF"] = 0,
        ["BHD"] = 3, ["IQD"] = 3, ["JOD"] = 3, ["KWD"] = 3, ["LYD"] = 3, ["OMR"] = 3, ["TND"] = 3
    };

    public IReadOnlyList<Transaction> Normalize(AnalysisInput input)
    {
        var result = new List<Transaction>();
        var seenReferences = new Dictionary<(string AccountId, string Reference), TransactionProvenance>();
        var seenContent = new Dictionary<string, TransactionProvenance>();
        var seenPages = new HashSet<(string AccountId, int PageOrder)>();

        foreach (var page in input.RawProviderResponsePages)
        {
            if (string.IsNullOrWhiteSpace(page.AccountId) || page.PageOrder < 0)
            {
                throw Invalid("account ID and non-negative page order are required");
            }

            if (page.AccountId.Length > TransactionColumnLimits.AccountId)
            {
                throw Invalid("account ID is too long");
            }

            // Transactions without an entry_reference get an ID from their position, so a repeated page order would
            // give two transactions the same ID.
            if (!seenPages.Add((page.AccountId, page.PageOrder)))
            {
                throw Invalid("page order must be unique per account");
            }

            using var document = ReadJson(page.RawJson);
            var index = 0;
            foreach (var node in RequireArray(document.RootElement, "transactions").EnumerateArray())
            {
                var provenance = new TransactionProvenance(page.AccountId, page.PageOrder, index++);
                var transaction = Parse(input.AnalysisId, node, provenance, seenReferences, seenContent);
                result.Add(transaction);
            }
        }

        return result;
    }

    private Transaction Parse(
        Guid analysisId,
        JsonElement node,
        TransactionProvenance provenance,
        Dictionary<(string AccountId, string Reference), TransactionProvenance> seenReferences,
        Dictionary<string, TransactionProvenance> seenContent)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            throw Invalid("transaction must be an object");
        }

        node.TryGetProperty("transaction_amount", out var amountNode);
        var currency = RequireText(amountNode, "currency");
        if (!IsCurrencyCode(currency))
        {
            throw Invalid("currency must be a three-letter code");
        }

        var amountText = RequireText(amountNode, "amount");
        var direction = RequireText(node, "credit_debit_indicator") switch
        {
            "CRDT" => TransactionDirection.Credit,
            "DBIT" => TransactionDirection.Debit,
            _ => throw Invalid("credit_debit_indicator must be CRDT or DBIT")
        };
        var amountMinor = ToMinorUnits(amountText, currency, direction);

        var entryReference = ReadOptionalText(node, "entry_reference");
        if (entryReference?.Length > TransactionColumnLimits.EntryReference)
        {
            throw Invalid("entry_reference is too long");
        }

        var bookingDate = ParseOptionalDate(node, "booking_date");
        var transactionDate = ParseOptionalDate(node, "transaction_date");
        var valueDate = ParseOptionalDate(node, "value_date");
        var remittance = ParseRemittanceInformation(node);

        // The first transaction with a reference keeps the reference-based ID. A repeat must still get its own ID
        // and row, so it falls back to its position, which is unique within the input.
        var idKey = $"pos:{provenance.PageOrder}:{provenance.Index}";
        if (entryReference is not null)
        {
            if (seenReferences.TryGetValue((provenance.AccountId, entryReference), out var first))
            {
                logger.LogWarning(
                    "Duplicate entry_reference in account {AccountId}: page {PageOrder} index {Index} repeats page {FirstPageOrder} index {FirstIndex}. Both transactions are kept.",
                    provenance.AccountId, provenance.PageOrder, provenance.Index, first.PageOrder, first.Index);
            }
            else
            {
                seenReferences[(provenance.AccountId, entryReference)] = provenance;
                idKey = $"ref:{entryReference}";
            }
        }
        else
        {
            // Without a reference, identical content on different pages is only a possible duplicate: two real
            // transactions can look the same.
            var contentKey = string.Join('\u001f',
                provenance.AccountId, amountMinor, currency, direction, bookingDate, transactionDate, valueDate,
                string.Join('\u001e', remittance));
            if (seenContent.TryGetValue(contentKey, out var first))
            {
                if (first.PageOrder != provenance.PageOrder)
                {
                    logger.LogWarning(
                        "Possible duplicate in account {AccountId}: page {PageOrder} index {Index} has the same content as page {FirstPageOrder} index {FirstIndex}. Both transactions are kept.",
                        provenance.AccountId, provenance.PageOrder, provenance.Index, first.PageOrder, first.Index);
                }
            }
            else
            {
                seenContent[contentKey] = provenance;
            }
        }

        return new Transaction(
            CreateTransactionId(analysisId, provenance.AccountId, idKey),
            provenance.AccountId,
            entryReference,
            amountMinor,
            currency,
            direction,
            bookingDate,
            transactionDate,
            valueDate,
            ReadCounterparty(node, direction),
            remittance,
            ReadMerchantCategoryCode(node, provenance),
            provenance);
    }

    private static bool IsCurrencyCode(string currency) =>
        currency.Length == 3 && currency.All(char.IsAsciiLetter);

    /// <summary>
    /// Returns the unsigned amount in minor units; the direction carries the sign. Some banks also sign debit
    /// amounts, which is accepted. A negative credit contradicts its indicator and is rejected.
    /// </summary>
    private static long ToMinorUnits(string amountText, string currency, TransactionDirection direction)
    {
        if (!decimal.TryParse(amountText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var amount))
        {
            throw Invalid("transaction amount must be a decimal");
        }

        if (amount < 0)
        {
            if (direction != TransactionDirection.Debit)
            {
                throw Invalid("transaction amount is negative but credit_debit_indicator is CRDT");
            }

            amount = -amount;
        }

        var digits = MinorUnitDigits.GetValueOrDefault(currency, 2);
        try
        {
            var scaled = amount * (decimal)Math.Pow(10, digits);
            // More decimals than the currency has would need rounding, which would silently change the amount.
            if (scaled != decimal.Truncate(scaled) || scaled > long.MaxValue)
            {
                throw Invalid("transaction amount does not fit the currency's minor units");
            }

            return (long)scaled;
        }
        catch (OverflowException)
        {
            throw Invalid("transaction amount does not fit the currency's minor units");
        }
    }

    /// <summary>
    /// Name-based (UUIDv5-style) ID: the same analysis, account and key always give the same ID.
    /// </summary>
    private static Guid CreateTransactionId(Guid analysisId, string accountId, string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{analysisId:N}|{accountId}|{key}"));
        var bytes = hash.AsSpan(0, 16);
        bytes[7] = (byte)((bytes[7] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    private static JsonDocument ReadJson(string? json)
    {
        if (json is null)
        {
            throw Invalid("payload must be valid JSON");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw Invalid("payload must be valid JSON");
        }

        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            document.Dispose();
            throw Invalid("payload must be an object");
        }

        return document;
    }

    private static JsonElement RequireArray(JsonElement parent, string name)
    {
        if (parent.ValueKind != JsonValueKind.Object ||
            !parent.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.Array)
        {
            throw Invalid($"{name} must be an array");
        }

        return value;
    }

    private static string RequireText(JsonElement parent, string name)
    {
        if (parent.ValueKind != JsonValueKind.Object ||
            !parent.TryGetProperty(name, out var value) ||
            value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
        {
            throw Invalid($"{name} must be a nonblank string");
        }

        return value.GetString()!;
    }

    private static string? ReadOptionalText(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            throw Invalid($"{name} must be a string");
        }

        return string.IsNullOrWhiteSpace(value.GetString()) ? null : value.GetString();
    }

    private static DateOnly? ParseOptionalDate(JsonElement parent, string name)
    {
        var value = ReadOptionalText(parent, name);
        if (value is null)
        {
            // A blank string is present but not a date. Only a missing or null value is "no date".
            if (parent.TryGetProperty(name, out var raw) && raw.ValueKind != JsonValueKind.Null)
            {
                throw Invalid($"{name} must be a valid date");
            }

            return null;
        }

        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            throw Invalid($"{name} must be a valid date");
        }

        return date;
    }

    private static List<string> ParseRemittanceInformation(JsonElement node)
    {
        if (!node.TryGetProperty("remittance_information", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return [];
        }

        if (value.ValueKind != JsonValueKind.Array)
        {
            throw Invalid("remittance_information must be an array of strings");
        }

        var result = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                throw Invalid("remittance_information must be an array of strings");
            }

            result.Add(item.GetString()!);
        }

        return result;
    }

    // For money going out the other party is the creditor, for money coming in the debtor.
    private static string? ReadCounterparty(JsonElement node, TransactionDirection direction) =>
        node.TryGetProperty(direction == TransactionDirection.Debit ? "creditor" : "debtor", out var party) &&
        party.ValueKind == JsonValueKind.Object &&
        party.TryGetProperty("name", out var name) &&
        name.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(name.GetString())
            ? Shorten(name.GetString()!, TransactionColumnLimits.Counterparty)
            : null;

    // The code is descriptive only, so a malformed value is dropped and logged rather than failing the analysis.
    private string? ReadMerchantCategoryCode(JsonElement node, TransactionProvenance provenance)
    {
        if (!node.TryGetProperty("merchant_category_code", out var value) || value.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String &&
            value.GetString() is { Length: TransactionColumnLimits.MerchantCategoryCode } code &&
            code.All(char.IsAsciiDigit))
        {
            return code;
        }

        logger.LogWarning(
            "Ignored malformed merchant_category_code in account {AccountId}, page {PageOrder} index {Index}: expected four digits.",
            provenance.AccountId, provenance.PageOrder, provenance.Index);
        return null;
    }

    // The counterparty is descriptive only, so an overlong name is cut rather than failing the analysis. A cut
    // never splits a surrogate pair.
    private static string Shorten(string value, int maxLength)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        var length = char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength;
        return value[..length];
    }

    private static TransactionNormalizationException Invalid(string detail) =>
        new($"Invalid analysis input: {detail}");
}
