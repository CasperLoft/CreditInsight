package com.creditinsight.analyser.analysis;

import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisResult;

/**
 * Business logic of the transaction analysis: summary, status and rule flags.
 *
 * <p>Receives the provider JSON unaltered and is responsible for parsing it, selected by
 * {@code provider_name}. Transport-agnostic; the gRPC layer validates the request before calling it.
 */
public interface TransactionAnalyser {

    AnalysisResult analyse(AnalysisRequest request);
}
