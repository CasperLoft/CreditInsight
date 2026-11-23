package com.creditinsight.analyser.analysis.grpc;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisStatus;
import com.creditinsight.analysis.v1.Transaction;
import com.creditinsight.analysis.v1.TransactionAnalysisServiceGrpc;
import com.creditinsight.analysis.v1.TransactionDirection;
import io.grpc.ManagedChannel;
import io.grpc.ManagedChannelBuilder;
import io.grpc.Status;
import io.grpc.StatusRuntimeException;
import org.junit.jupiter.api.Test;
import org.springframework.boot.grpc.test.autoconfigure.LocalGrpcServerPort;
import org.springframework.boot.test.context.SpringBootTest;

@SpringBootTest(properties = "spring.grpc.server.port=0")
class RealAnalysisGrpcTests {
    @LocalGrpcServerPort private int port;

    @Test
    void analysesTransactionsAndFlagsThemByTransactionId() {
        ManagedChannel channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        try {
            var client = TransactionAnalysisServiceGrpc.newBlockingStub(channel);
            var request = request()
                    .addTransactions(transaction("tx-1").setEntryReference("ref-1")
                            .addRemittanceInformation("Overførsel, konto nr. 123"))
                    .addTransactions(transaction("tx-2").addRemittanceInformation("OVERFØRSEL, KONTO NR. 456"))
                    .addTransactions(transaction("tx-3").setDirection(TransactionDirection.TRANSACTION_DIRECTION_CREDIT)
                            .addRemittanceInformation("Shop"))
                    .build();

            var result = client.analyseTransactions(request);

            assertThat(result.getAnalysisId()).isEqualTo("analysis-1");
            assertThat(result.getStatus()).isEqualTo(AnalysisStatus.ANALYSIS_STATUS_COMPLETED);
            assertThat(result.getSummary().getTransactionCount()).isEqualTo(3);
            assertThat(result.getSummary().getCurrencyTotalsCount()).isZero();
            assertThat(result.getFlagsCount()).isEqualTo(2);
            var first = result.getFlags(0);
            assertThat(first.getRuleId()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
            assertThat(first.getExplanation()).isNotBlank();
            assertThat(first.getReason()).contains("overførsel, konto nr");
            assertThat(first.getTransactionIdsList()).containsExactly("tx-1");
            // A transaction without a bank reference is flagged the same way, by its ID.
            assertThat(result.getFlags(1).getTransactionIdsList()).containsExactly("tx-2");
            assertThat(client.analyseTransactions(request().build()).getFlagsCount()).isZero();
        } finally { channel.shutdownNow(); }
    }

    @Test
    void rejectsInvalidTransactionsWithoutEchoingTheirValues() {
        ManagedChannel channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        try {
            var client = TransactionAnalysisServiceGrpc.newBlockingStub(channel);
            assertInvalid(() -> client.analyseTransactions(request().addTransactions(transaction("").build()).build()));
            assertInvalid(() -> client.analyseTransactions(request()
                    .addTransactions(transaction("tx-1").setAccountId(" ")).build()));
            assertInvalid(() -> client.analyseTransactions(request()
                    .addTransactions(transaction("tx-1").setAmountMinor(-1)).build()));
            assertInvalid(() -> client.analyseTransactions(request()
                    .addTransactions(transaction("tx-1").clearDirection()).build()));
            assertInvalid(() -> client.analyseTransactions(request()
                    .addTransactions(transaction("tx-1").setBookingDate("secret")).build()));
        } finally { channel.shutdownNow(); }
    }

    private static void assertInvalid(Runnable call) {
        assertThatThrownBy(call::run).isInstanceOfSatisfying(StatusRuntimeException.class, e -> {
            assertThat(e.getStatus().getCode()).isEqualTo(Status.Code.INVALID_ARGUMENT);
            assertThat(e.getStatus().getDescription()).doesNotContain("secret");
        });
    }

    private static AnalysisRequest.Builder request() {
        return AnalysisRequest.newBuilder().setAnalysisId("analysis-1");
    }

    private static Transaction.Builder transaction(String id) {
        return Transaction.newBuilder().setTransactionId(id).setAccountId("account-1").setAmountMinor(500)
                .setCurrency("DKK").setDirection(TransactionDirection.TRANSACTION_DIRECTION_DEBIT);
    }
}
