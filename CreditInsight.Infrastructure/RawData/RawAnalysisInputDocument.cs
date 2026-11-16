using System.Buffers;
using System.Text.Json;
using CreditInsight.Application.OpenBanking;

namespace CreditInsight.Infrastructure.RawData;

/// <summary>
/// The JSON document stored per analysis: the session response and every transaction page, grouped by account in
/// the order they were retrieved.
/// </summary>
/// <remarks>
/// Provider responses are embedded as raw JSON values, not re-serialized or quoted as strings, so each one keeps the
/// exact text Enable Banking returned. Shape:
/// <code>
/// { "schemaVersion": 1, "analysisId": "...", "provider": "...", "providerSessionId": "...",
///   "session": { "retrievedAtUtc": "...", "response": { ... } },
///   "accounts": [ { "accountId": "...", "pages": [ { "pageOrder": 0, "retrievedAtUtc": "...", "response": { ... } } ] } ] }
/// </code>
/// </remarks>
public static class RawAnalysisInputDocument
{
    public const int SchemaVersion = 1;

    public static BinaryData Serialize(AnalysisInput input)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", SchemaVersion);
            writer.WriteString("analysisId", input.AnalysisId);
            writer.WriteString("provider", input.ProviderName);
            writer.WriteString("providerSessionId", input.ProviderSessionId);

            writer.WriteStartObject("session");
            writer.WriteString("retrievedAtUtc", input.RetrievedAtUtc);
            writer.WritePropertyName("response");
            writer.WriteRawValue(input.RawProviderSessionJson);
            writer.WriteEndObject();

            writer.WriteStartArray("accounts");
            foreach (var account in GroupByAccountInRetrievalOrder(input.RawProviderResponsePages))
            {
                writer.WriteStartObject();
                writer.WriteString("accountId", account.Key);
                writer.WriteStartArray("pages");
                foreach (var page in account)
                {
                    writer.WriteStartObject();
                    writer.WriteNumber("pageOrder", page.PageOrder);
                    writer.WriteString("retrievedAtUtc", page.RetrievedAtUtc);
                    writer.WritePropertyName("response");
                    writer.WriteRawValue(page.RawJson);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
        }

        return new BinaryData(buffer.WrittenMemory);
    }

    /// <exception cref="JsonException">The content is not valid JSON.</exception>
    /// <exception cref="InvalidDataException">The content is not a supported raw analysis input document.</exception>
    public static AnalysisInput Deserialize(BinaryData content)
    {
        using var document = JsonDocument.Parse(content);
        var root = document.RootElement;
        try
        {
            var schemaVersion = root.GetProperty("schemaVersion").GetInt32();
            if (schemaVersion != SchemaVersion)
            {
                throw new InvalidDataException($"Unsupported raw analysis input schema version {schemaVersion}.");
            }

            var session = root.GetProperty("session");
            var pages = new List<RawProviderResponsePage>();
            foreach (var account in root.GetProperty("accounts").EnumerateArray())
            {
                var accountId = account.GetProperty("accountId").GetString()!;
                foreach (var page in account.GetProperty("pages").EnumerateArray())
                {
                    pages.Add(new RawProviderResponsePage(
                        accountId,
                        page.GetProperty("pageOrder").GetInt32(),
                        // GetRawText returns the stored bytes of the value unchanged.
                        page.GetProperty("response").GetRawText(),
                        page.GetProperty("retrievedAtUtc").GetDateTimeOffset()));
                }
            }

            return new AnalysisInput(
                root.GetProperty("analysisId").GetGuid(),
                root.GetProperty("provider").GetString()!,
                root.GetProperty("providerSessionId").GetString(),
                session.GetProperty("response").GetRawText(),
                session.GetProperty("retrievedAtUtc").GetDateTimeOffset(),
                pages);
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("The raw analysis input document is malformed.", exception);
        }
    }

    // GroupBy keeps the order in which each key first appears, and the element order within each group.
    private static IEnumerable<IGrouping<string, RawProviderResponsePage>> GroupByAccountInRetrievalOrder(
        IEnumerable<RawProviderResponsePage> pages) =>
        pages.GroupBy(page => page.AccountId, StringComparer.Ordinal);
}
