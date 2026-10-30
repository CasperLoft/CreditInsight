package com.creditinsight.analyser.analysis;

import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisResult;
import com.creditinsight.analysis.v1.AnalysisStatus;
import org.springframework.stereotype.Component;

/**
 * Stand-in until the real analysis exists: returns a valid, empty result so the .NET to Java path can be tested.
 * Replace this class with the real {@link TransactionAnalyser}.
 */
@Component
class PlaceholderTransactionAnalyser implements TransactionAnalyser {

    @Override
    public AnalysisResult analyse(AnalysisRequest request) {
        return AnalysisResult.newBuilder()
                .setAnalysisId(request.getAnalysisId())
                .setStatus(AnalysisStatus.ANALYSIS_STATUS_COMPLETED)
                .build();
    }
}
