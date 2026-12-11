package com.creditinsight.analyser.analysis.grpc;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisStatus;
import com.creditinsight.analysis.v1.CurrencyTotal;
import com.creditinsight.analysis.v1.FlagSeverity;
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
                            .setBookingDate("2026-11-30").addRemittanceInformation("Shop"))
                    .addTransactions(transaction("tx-4").setDirection(TransactionDirection.TRANSACTION_DIRECTION_CREDIT)
                            .setAmountMinor(2_000).setValueDate("2026-09-01"))
                    .build();

            var result = client.analyseTransactions(request);

            assertThat(result.getAnalysisId()).isEqualTo("analysis-1");
            assertThat(result.getStatus()).isEqualTo(AnalysisStatus.ANALYSIS_STATUS_COMPLETED);
            assertThat(result.getSummary().getTransactionCount()).isEqualTo(4);
            // Two debits of 500 and credits of 500 and 2,000, all in DKK.
            assertThat(result.getSummary().getCurrencyTotalsList()).containsExactly(CurrencyTotal.newBuilder()
                    .setCurrency("DKK").setTotalInMinor(2_500).setTotalOutMinor(1_000).setDiscretionaryMinor(1_500)
                    // No credit is categorized as income, and the two uncategorized debits are other spending.
                    .setVariableSpendingMinor(1_000).setRemainingMinor(-1_000)
                    .build());
            // tx-4 has only a value date, which is used when the booking and transaction dates are missing.
            assertThat(result.getSummary().getPeriodStart()).isEqualTo("2026-09-01");
            assertThat(result.getSummary().getPeriodEnd()).isEqualTo("2026-11-30");
            // No Counterparties service runs in this test, so the last flag says categorization did not complete.
            assertThat(result.getFlagsCount()).isEqualTo(3);
            assertThat(result.getFlags(2).getRuleId()).isEqualTo("CATEGORIZATION_INCOMPLETE");
            var first = result.getFlags(0);
            assertThat(first.getRuleId()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
            assertThat(first.getExplanation()).isNotBlank();
            assertThat(first.getReason()).contains("overførsel, konto nr");
            assertThat(first.getSeverity()).isEqualTo(FlagSeverity.FLAG_SEVERITY_MEDIUM);
            assertThat(first.getTransactionIdsList()).containsExactly("tx-1");
            // A transaction without a bank reference is flagged the same way, by its ID.
            assertThat(result.getFlags(1).getTransactionIdsList()).containsExactly("tx-2");
            var empty = client.analyseTransactions(request().build());
            assertThat(empty.getFlagsCount()).isZero();
            assertThat(empty.getSummary().getCurrencyTotalsCount()).isZero();
            assertThat(empty.getSummary().hasPeriodStart()).isFalse();
            assertThat(empty.getSummary().hasPeriodEnd()).isFalse();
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
            assertInvalid(() -> client.analyseTransactions(request()
                    .addTransactions(transaction("tx-1").setAmountMinor(Long.MAX_VALUE))
                    .addTransactions(transaction("tx-2").setAmountMinor(1)).build()));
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
