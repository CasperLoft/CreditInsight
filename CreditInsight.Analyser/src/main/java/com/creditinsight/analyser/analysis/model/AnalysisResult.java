package com.creditinsight.analyser.analysis.model;

import java.util.List;

/** Findings associated with the stored input that produced them. */
public record AnalysisResult(String analysisId, List<AnalysisFlag> flags) {
    public AnalysisResult {
        flags = List.copyOf(flags);
    }
}
