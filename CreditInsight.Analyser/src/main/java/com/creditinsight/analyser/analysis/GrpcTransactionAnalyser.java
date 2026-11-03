package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.input.ProviderPage;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisResult;
import com.creditinsight.analysis.v1.AnalysisStatus;
import com.creditinsight.analysis.v1.AnalysisSummary;
import com.creditinsight.analysis.v1.TransactionReference;
import org.springframework.stereotype.Component;

/** Maps the shared contract to the transport-independent analysis coordinator. */
@Component
class GrpcTransactionAnalyser implements TransactionAnalyser {
    private final AnalysisCoordinator coordinator;

    GrpcTransactionAnalyser(AnalysisCoordinator coordinator) { this.coordinator = coordinator; }

    @Override
    public AnalysisResult analyse(AnalysisRequest request) {
        if (!request.getProviderName().equals("Enable Banking")) {
            throw new IllegalArgumentException("Unsupported provider");
        }
        var pages = request.getProviderResponsePagesList().stream()
                .map(p -> new ProviderPage(p.getAccountId(), p.getPageOrder(), p.getRawJson())).toList();
        var result = coordinator.analyse(request.getAnalysisId(), pages);
        var response = AnalysisResult.newBuilder().setAnalysisId(result.analysisId())
                .setStatus(AnalysisStatus.ANALYSIS_STATUS_COMPLETED)
                .setSummary(AnalysisSummary.newBuilder().setTransactionCount(result.transactionCount()));
        for (var flag : result.flags()) {
            var reference = flag.transactionReference();
            var wireRef = TransactionReference.newBuilder().setAccountId(reference.accountId())
                    .setPageOrder(reference.pageIndex()).setTransactionIndex(reference.transactionIndex());
            var wireFlag = com.creditinsight.analysis.v1.AnalysisFlag.newBuilder()
                    .setRuleId(flag.code()).setExplanation(flag.explanation()).setReason(flag.reason());
            if (reference.entryReference() != null) {
                wireRef.setEntryReference(reference.entryReference());
                wireFlag.addTransactionIds(reference.entryReference());
            }
            response.addFlags(wireFlag.addTransactionReferences(wireRef));
        }
        return response.build();
    }
}
