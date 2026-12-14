using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using Microsoft.EntityFrameworkCore;

namespace CreditInsight.Infrastructure.Persistence;

/// <summary>
/// Stores each analysis result as one row: the status and time as columns, and the complete result (summary, flags
/// and their transaction references) as JSON in the same shape the API returns.
/// </summary>
public sealed class SqlAnalysisResultRepository(CreditInsightDbContext dbContext) : IAnalysisResultRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public async Task StoreAsync(
        TransactionAnalysisResult result,
        DateTimeOffset analysedAtUtc,
        CancellationToken cancellationToken = default)
    {
        dbContext.AnalysisResults.Add(new AnalysisResultEntity
        {
            AnalysisId = result.AnalysisId,
            Status = result.Status,
            AnalysedAtUtc = analysedAtUtc,
            ResultJson = JsonSerializer.Serialize(result, JsonOptions),
            ClaudeCallsJson = JsonSerializer.Serialize(result.ClaudeCalls, JsonOptions)
        });

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        // Database messages can contain server names and statement details, so callers get a generic message.
        catch (Exception exception) when (exception is DbUpdateException or DbException)
        {
            throw new AnalysisResultPersistenceException("The analysis result could not be stored.", exception);
        }
    }

    public async Task<IReadOnlyList<ClaudeCallDiagnostic>?> GetClaudeCallsAsync(Guid analysisId, CancellationToken cancellationToken = default)
    {
        var input = await dbContext.AnalysisInputs.AsNoTracking()
            .Where(x => x.AnalysisId == analysisId)
            .Select(x => new { Calls = dbContext.AnalysisResults.Where(r => r.AnalysisId == x.AnalysisId)
                .Select(r => r.ClaudeCallsJson).SingleOrDefault() })
            .SingleOrDefaultAsync(cancellationToken);
        if (input is null) return null;
        return input.Calls is null ? [] : JsonSerializer.Deserialize<List<ClaudeCallDiagnostic>>(input.Calls, JsonOptions) ?? [];
    }

    public async Task<TransactionAnalysisResult?> GetAsync(Guid analysisId, CancellationToken cancellationToken = default)
    {
        var resultJson = await dbContext.AnalysisResults
            .AsNoTracking()
            .Where(x => x.AnalysisId == analysisId)
            .Select(x => x.ResultJson)
            .SingleOrDefaultAsync(cancellationToken);

        return resultJson is null ? null : JsonSerializer.Deserialize<TransactionAnalysisResult>(resultJson, JsonOptions);
    }
}
