package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.Transaction;
import java.util.List;

/** Evaluates transactions and returns findings that need review. */
public interface AnalysisRule {
    List<AnalysisFlag> evaluate(List<Transaction> transactions);
}
