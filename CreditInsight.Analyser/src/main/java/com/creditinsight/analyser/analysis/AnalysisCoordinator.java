package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.rules.AnalysisRule;
import com.creditinsight.analyser.input.EnableBankingTransactionParser;
import com.creditinsight.analyser.input.ProviderPage;
import java.util.List;
import java.util.Objects;

/** Coordinates parsing and rule evaluation independently of transport. */
public final class AnalysisCoordinator {
    private final EnableBankingTransactionParser parser;
    private final List<AnalysisRule> rules;

    public AnalysisCoordinator(EnableBankingTransactionParser parser, List<AnalysisRule> rules) {
        this.parser = Objects.requireNonNull(parser);
        this.rules = List.copyOf(rules);
    }

    public AnalysisResult analyse(String analysisId, String json) {
        validateId(analysisId);
        return evaluate(analysisId, parser.parse(json));
    }

    public AnalysisResult analyse(String analysisId, List<ProviderPage> pages) {
        validateId(analysisId);
        return evaluate(analysisId, parser.parse(pages));
    }

    private AnalysisResult evaluate(String analysisId, List<Transaction> transactions) {
        List<AnalysisFlag> flags = rules.stream()
                .flatMap(rule -> rule.evaluate(transactions).stream())
                .toList();
        return new AnalysisResult(analysisId, transactions.size(), flags);
    }

    private static void validateId(String analysisId) {
        if (analysisId == null || analysisId.isBlank()) {
            throw new IllegalArgumentException("analysisId must not be blank");
        }
    }
}
