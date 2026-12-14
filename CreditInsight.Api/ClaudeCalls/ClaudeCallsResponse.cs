using System.Text.Json;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;

namespace CreditInsight.Api.ClaudeCalls;

public sealed record ClaudeCallsResponse(Guid AnalysisId, IReadOnlyList<ClaudeCallView> Calls)
{
    public static ClaudeCallsResponse Create(Guid analysisId, IReadOnlyList<ClaudeCallDiagnostic> calls,
        IReadOnlyList<Transaction> transactions)
    {
        var byId = transactions.ToDictionary(t => t.TransactionId);
        return new ClaudeCallsResponse(analysisId, calls.Select(call => MapCall(call, byId)).ToList());
    }

    private static ClaudeCallView MapCall(ClaudeCallDiagnostic call, IReadOnlyDictionary<Guid, Transaction> transactions)
    {
        var suggestions = ReadSuggestions(call);
        var items = new List<ClaudeTransactionView>();
        foreach (var input in call.Inputs)
        {
            suggestions.TryGetValue(input.InputId, out var suggestion);
            foreach (var transactionId in input.TransactionIds)
            {
                Transaction? transaction = null;
                if (Guid.TryParse(transactionId, out var id)) transactions.TryGetValue(id, out transaction);
                items.Add(new ClaudeTransactionView(transactionId, transaction?.BookingDate, transaction?.Counterparty,
                    transaction is null || transaction.RemittanceInformation.Count == 0 ? null : string.Join('\n', transaction.RemittanceInformation),
                    transaction?.AmountMinor, transaction?.Currency, transaction?.Direction,
                    new ClaudeDecisionView(suggestion?.Label, suggestion?.Confidence, suggestion?.Explanation, input.MerchantDecision),
                    new ClaudeDecisionView(suggestion?.Category, suggestion?.CategoryConfidence, suggestion?.CategoryExplanation, input.CategoryDecision)));
            }
        }
        return new ClaudeCallView(call.StartedAtUtc, call.Model, call.PromptVersion, call.DurationMs, call.HttpStatus,
            string.IsNullOrEmpty(call.FailureType) ? null : call.FailureType, call.InputTokens, call.OutputTokens, items,
            new ClaudeRawExchange(ReadRawBody(call.RequestBody), ReadRawBody(call.ResponseBody)));
    }

    private static object? ReadRawBody(string? body)
    {
        if (string.IsNullOrEmpty(body)) return null;
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.Clone();
        }
        catch (JsonException) { return body; }
    }

    // Provider bodies are retained as received. Malformed or rejected responses must not prevent inspection of a call.
    private static Dictionary<int, Suggestion> ReadSuggestions(ClaudeCallDiagnostic call)
    {
        var result = new Dictionary<int, Suggestion>();
        if (call.FailureType.Length != 0 || call.HttpStatus != 200 || string.IsNullOrEmpty(call.ResponseBody)) return result;
        try
        {
            using var envelope = JsonDocument.Parse(call.ResponseBody);
            if (!envelope.RootElement.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) return result;
            var texts = content.EnumerateArray().Where(b => Text(b, "type") == "text").ToList();
            if (texts.Count != 1 || Text(texts[0], "text") is not { } body) return result;
            using var output = JsonDocument.Parse(body);
            if (!output.RootElement.TryGetProperty("results", out var entries) || entries.ValueKind != JsonValueKind.Array) return result;
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object || !entry.TryGetProperty("id", out var idElement)
                    || !idElement.TryGetInt32(out var id) || result.ContainsKey(id)) return new();
                result.Add(id, new Suggestion(Text(entry, "label"), Text(entry, "confidence"), Text(entry, "explanation"),
                    Text(entry, "category"), Text(entry, "category_confidence"), Text(entry, "category_explanation")));
            }
        }
        catch (JsonException) { return new(); }
        catch (InvalidOperationException) { return new(); }
        return result;
    }

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private sealed record Suggestion(string? Label, string? Confidence, string? Explanation,
        string? Category, string? CategoryConfidence, string? CategoryExplanation);
}

public sealed record ClaudeCallView(string StartedAtUtc, string Model, string PromptVersion, long DurationMs,
    int? HttpStatus, string? FailureType, long? InputTokens, long? OutputTokens,
    IReadOnlyList<ClaudeTransactionView> Transactions, ClaudeRawExchange Raw);

public sealed record ClaudeRawExchange(object? Request, object? Response);

public sealed record ClaudeTransactionView(string TransactionId, DateOnly? BookingDate, string? Counterparty,
    string? Description, long? AmountMinor, string? Currency, TransactionDirection? Direction,
    ClaudeDecisionView Merchant, ClaudeDecisionView Category);

public sealed record ClaudeDecisionView(string? Suggestion, string? Confidence, string? Explanation, string Decision);
