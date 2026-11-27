package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.rules.AnalysisRule;
import java.util.List;

/** Runs the analysis rules over normalized transactions, independently of transport. */
public final class AnalysisCoordinator {
    private final List<AnalysisRule> rules;

    public AnalysisCoordinator(List<AnalysisRule> rules) {
        this.rules = List.copyOf(rules);
    }

    public AnalysisResult analyse(String analysisId, List<Transaction> transactions) {
        if (analysisId == null || analysisId.isBlank()) {
            throw new IllegalArgumentException("analysisId must not be blank");
        }
        List<AnalysisFlag> flags = rules.stream()
                .flatMap(rule -> rule.evaluate(transactions).stream())
                .toList();
        return new AnalysisResult(analysisId, transactions.size(), flags);
    }
}
