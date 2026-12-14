using CreditInsight.Application.Abstractions;
using CreditInsight.Application.Analysis;
using CreditInsight.Application.Transactions;
using Microsoft.Extensions.Logging;

namespace CreditInsight.Application.OpenBanking;

/// <summary>
/// Runs the proof-of-concept pipeline for one completed bank authorization: retrieve the provider data, store it
/// unaltered, normalize it into transactions and store those, send the transactions to the analysis service, then
/// store the result. The steps run in that order, so the raw data and the normalized transactions are always stored
/// before analysis is requested, a result is only returned once it is stored, and every step shares one analysis ID.
/// </summary>
/// <remarks>
/// The pipeline is synchronous for the POC. Normalization takes the stored <see cref="AnalysisInput"/> as its only
/// input, read back from storage rather than taken from memory, so it can move to a background worker later
/// without changing retrieval or storage. The analysis service never receives provider JSON.
/// </remarks>
public sealed class OpenBankingAnalysisOrchestrator(
    OpenBankingCallbackProcessor collector,
    IAnalysisInputRepository analysisInputs,
    ITransactionNormalizer normalizer,
    ITransactionRepository transactionRepository,
    ITransactionAnalysisClient analysisClient,
    IAnalysisResultRepository analysisResults,
    TimeProvider clock,
    ILogger<OpenBankingAnalysisOrchestrator> logger)
{
    /// <exception cref="OpenBankingAnalysisException">
    /// A step failed. It carries the analysis ID and, as its inner exception, the
    /// <see cref="EnableBankingApiException"/>, <see cref="AnalysisInputPersistenceException"/>,
    /// <see cref="TransactionNormalizationException"/>, <see cref="TransactionPersistenceException"/>,
    /// <see cref="TransactionAnalysisException"/> or <see cref="AnalysisResultPersistenceException"/> that caused it.
    /// </exception>
    public async Task<CompletedOpenBankingAnalysis> RunAsync(
        string authorizationCode,
        int transactionLookbackDays,
        CancellationToken cancellationToken = default)
    {
        // Created first so every log line and error response of this run can be correlated, even when it
        // fails before anything is stored.
        var analysisId = Guid.NewGuid();
        using var _ = logger.BeginScope(new Dictionary<string, object> { ["AnalysisId"] = analysisId });

        string? accountHolderName;
        try
        {
            var collected = await collector.CollectAsync(
                analysisId, authorizationCode, transactionLookbackDays, cancellationToken);
            accountHolderName = AccountHolderName.FromSession(collected.RawProviderSessionJson);
        }
        catch (Exception exception) when (exception is EnableBankingApiException or AnalysisInputPersistenceException)
        {
            throw new OpenBankingAnalysisException(analysisId, inputStored: false, exception);
        }

        // The analyser gets what was stored, not what is in memory, so every analysis can be repeated from storage.
        AnalysisInput input;
        try
        {
            input = await analysisInputs.GetAsync(analysisId, cancellationToken)
                ?? throw new AnalysisInputPersistenceException("The stored analysis input could not be found.");
        }
        catch (AnalysisInputPersistenceException exception)
        {
            throw new OpenBankingAnalysisException(analysisId, inputStored: true, exception, accountHolderName);
        }

        logger.LogInformation(
            "Stored analysis input {AnalysisId} with {AccountCount} accounts and {PageCount} provider response pages.",
            analysisId,
            input.RawProviderResponsePages.Select(page => page.AccountId).Distinct().Count(),
            input.RawProviderResponsePages.Count);

        // Normalized from the stored input, never from memory, so the same stored blob always gives the same
        // transactions and IDs. They are stored before analysis is requested.
        IReadOnlyList<Transaction> transactions;
        try
        {
            transactions = normalizer.Normalize(input);
            await transactionRepository.StoreAsync(analysisId, transactions, cancellationToken);
        }
        catch (Exception exception) when (exception is TransactionNormalizationException or TransactionPersistenceException)
        {
            throw new OpenBankingAnalysisException(analysisId, inputStored: true, exception, accountHolderName);
        }

        logger.LogInformation("Stored {TransactionCount} normalized transactions for {AnalysisId}.",
            transactions.Count, analysisId);

        TransactionAnalysisResult result;
        try
        {
            result = await analysisClient.AnalyseAsync(analysisId, transactions, cancellationToken);
        }
        catch (TransactionAnalysisException exception)
        {
            throw new OpenBankingAnalysisException(analysisId, inputStored: true, exception, accountHolderName);
        }

        // Stored before it is returned, so a caller never sees a result that cannot be found again later.
        try
        {
            await analysisResults.StoreAsync(result, clock.GetUtcNow(), cancellationToken);
        }
        catch (AnalysisResultPersistenceException exception)
        {
            throw new OpenBankingAnalysisException(analysisId, inputStored: true, exception, accountHolderName);
        }

        logger.LogInformation(
            "Stored analysis result {AnalysisId} with status {Status}, {TransactionCount} transactions and {FlagCount} flags.",
            analysisId,
            result.Status,
            result.Summary.TransactionCount,
            result.Flags.Count);

        return new CompletedOpenBankingAnalysis(result, accountHolderName);
    }
}

/// <param name="Result">The stored analysis result.</param>
/// <param name="AccountHolderName">The holder name the bank gave for the authorized accounts, or null.</param>
public sealed record CompletedOpenBankingAnalysis(TransactionAnalysisResult Result, string? AccountHolderName);

/// <summary>
/// A step of the open-banking analysis pipeline failed. <see cref="Exception.InnerException"/> identifies the step.
/// </summary>
public sealed class OpenBankingAnalysisException(
    Guid analysisId,
    bool inputStored,
    Exception innerException,
    string? accountHolderName = null)
    : Exception("The open-banking analysis pipeline failed.", innerException)
{
    public Guid AnalysisId { get; } = analysisId;

    /// <summary>The holder name the bank gave, when the failure came after the bank data was retrieved.</summary>
    public string? AccountHolderName { get; } = accountHolderName;

    /// <summary>True when the raw provider data was stored before the failure, so it can be found by
    /// <see cref="AnalysisId"/>.</summary>
    public bool InputStored { get; } = inputStored;
}
