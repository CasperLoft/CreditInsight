package com.creditinsight.analyser.analysis.model;

import java.util.List;
import java.util.Objects;

/**
 * An explainable finding: the rule that raised it, why, how severe it is, and the IDs of the transactions behind it.
 * {@code transactionIds} is empty for a summary flag that no single transaction caused.
 */
public record AnalysisFlag(
        String code, String explanation, String reason, FlagSeverity severity, List<String> transactionIds) {
    public AnalysisFlag {
        Objects.requireNonNull(severity, "severity");
        transactionIds = List.copyOf(transactionIds);
    }
}
