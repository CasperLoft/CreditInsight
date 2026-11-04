package com.creditinsight.analyser.analysis.grpc;

import com.creditinsight.analyser.analysis.TransactionAnalyser;
import com.creditinsight.analyser.input.TransactionParsingException;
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
        // Requests without pages are valid and contain zero transactions.
        if (request.getProviderName().isBlank()) {
            responseObserver.onError(
                    Status.INVALID_ARGUMENT.withDescription("provider_name is required").asRuntimeException());
            return;
        }

        try {
            responseObserver.onNext(analyser.analyse(request));
            responseObserver.onCompleted();
        } catch (TransactionParsingException | IllegalArgumentException e) {
            responseObserver.onError(Status.INVALID_ARGUMENT.withDescription(e.getMessage()).asRuntimeException());
        }
    }
}
