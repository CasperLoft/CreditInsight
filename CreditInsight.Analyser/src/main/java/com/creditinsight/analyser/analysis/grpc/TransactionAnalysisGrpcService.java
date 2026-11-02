package com.creditinsight.analyser.analysis.grpc;

import com.creditinsight.analyser.analysis.TransactionAnalyser;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisResult;
import com.creditinsight.analysis.v1.TransactionAnalysisServiceGrpc;
import io.grpc.Status;
import io.grpc.stub.StreamObserver;
import org.springframework.stereotype.Service;

/**
 * gRPC endpoint for {@code creditinsight.analysis.v1.TransactionAnalysisService}. Validates the request and
 * delegates the analysis to {@link TransactionAnalyser}; it holds no business logic.
 */
@Service
class TransactionAnalysisGrpcService extends TransactionAnalysisServiceGrpc.TransactionAnalysisServiceImplBase {

    private final TransactionAnalyser analyser;

    TransactionAnalysisGrpcService(TransactionAnalyser analyser) {
        this.analyser = analyser;
    }

    @Override
    public void analyseTransactions(AnalysisRequest request, StreamObserver<AnalysisResult> responseObserver) {
        if (request.getAnalysisId().isBlank()) {
            responseObserver.onError(
                    Status.INVALID_ARGUMENT.withDescription("analysis_id is required").asRuntimeException());
            return;
        }
        // The provider name decides how the raw JSON is parsed. Requests without pages are valid:
        // a session without accounts is an analysis with insufficient data, not a malformed request.
        if (request.getProviderName().isBlank()) {
            responseObserver.onError(
                    Status.INVALID_ARGUMENT.withDescription("provider_name is required").asRuntimeException());
            return;
        }

        responseObserver.onNext(analyser.analyse(request));
        responseObserver.onCompleted();
    }
}
