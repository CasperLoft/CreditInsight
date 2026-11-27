package com.creditinsight.analyser.analysis.model;

import java.util.List;

/**
 * The totals and findings of one analysis, associated with the stored input that produced them. {@code period} is null
 * when no transaction has a date.
 */
public record AnalysisResult(
        String analysisId, int transactionCount, AnalysisPeriod period, List<CurrencyTotal> currencyTotals,
        List<AnalysisFlag> flags) {
    public AnalysisResult {
        currencyTotals = List.copyOf(currencyTotals);
        flags = List.copyOf(flags);
    }
}
