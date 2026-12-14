package com.creditinsight.analyser.analysis.model;

import java.util.List;

/**
 * The totals, budgets and findings of one analysis, associated with the stored input that produced them.
 * {@code period} is null when no transaction has a date. {@code budgets} has one entry per currency in
 * {@code currencyTotals}, in the same order.
 */
public record AnalysisResult(
        String analysisId, int transactionCount, AnalysisPeriod period, List<CurrencyTotal> currencyTotals,
        List<CurrencyBudget> budgets, List<AnalysisFlag> flags, List<CategorizedTransaction> categorizedTransactions) {
    public AnalysisResult {
        currencyTotals = List.copyOf(currencyTotals);
        budgets = List.copyOf(budgets);
        flags = List.copyOf(flags);
        categorizedTransactions = List.copyOf(categorizedTransactions);
    }
}
