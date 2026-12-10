package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.categorization.TransactionCategorizer;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.rules.AnalysisRule;
import java.util.List;

/**
 * Works out the period and per-currency totals of normalized transactions, categorizes them and runs the analysis
 * rules over the categorized transactions, independently of transport.
 */
public final class AnalysisCoordinator {
    private final TransactionCategorizer categorizer;
    private final List<AnalysisRule> rules;

    public AnalysisCoordinator(TransactionCategorizer categorizer, List<AnalysisRule> rules) {
        this.categorizer = categorizer;
        this.rules = List.copyOf(rules);
    }

    public AnalysisResult analyse(String analysisId, List<Transaction> transactions) {
        if (analysisId == null || analysisId.isBlank()) {
            throw new IllegalArgumentException("analysisId must not be blank");
        }
        List<CategorizedTransaction> categorized = categorize(transactions);
        List<AnalysisFlag> flags = rules.stream()
                .flatMap(rule -> rule.evaluate(categorized).stream())
                .toList();
        return new AnalysisResult(analysisId, transactions.size(), AnalysisPeriods.covering(transactions).orElse(null),
                CurrencyTotals.calculate(transactions), flags);
    }

    /** Guards the categorizer contract: one result per transaction, in the same order. */
    private List<CategorizedTransaction> categorize(List<Transaction> transactions) {
        List<CategorizedTransaction> categorized = categorizer.categorize(transactions);
        if (categorized.size() != transactions.size()) {
            throw new IllegalStateException("The categorizer must return one result per transaction");
        }
        for (int i = 0; i < transactions.size(); i++) {
            if (categorized.get(i).transaction() != transactions.get(i)) {
                throw new IllegalStateException("The categorizer must keep the order of the transactions");
            }
        }
        return categorized;
    }
}
