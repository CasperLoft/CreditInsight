package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import java.util.List;

/** Evaluates categorized transactions and returns findings that need review. Deterministic: no AI, no I/O. */
public interface AnalysisRule {
    List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions);
}
