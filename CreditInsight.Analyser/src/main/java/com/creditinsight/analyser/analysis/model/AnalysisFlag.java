package com.creditinsight.analyser.analysis.model;

/** An explainable finding and the ID of the transaction that prompted it. */
public record AnalysisFlag(String code, String explanation, String reason, String transactionId) {
}
