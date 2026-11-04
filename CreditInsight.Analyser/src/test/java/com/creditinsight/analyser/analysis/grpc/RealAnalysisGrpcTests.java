package com.creditinsight.analyser.analysis.grpc;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisStatus;
import com.creditinsight.analysis.v1.ProviderResponsePage;
import com.creditinsight.analysis.v1.TransactionAnalysisServiceGrpc;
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
    void analysesPagesAndReturnsStructuredReferences() {
        ManagedChannel channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        try {
            var client = TransactionAnalysisServiceGrpc.newBlockingStub(channel);
            var request = request().addProviderResponsePages(page("a", 4, """
                    {"transactions":[
                      {"entry_reference":"ref-1","transaction_amount":{"amount":"5.00","currency":"DKK"},
                       "credit_debit_indicator":"DBIT","remittance_information":["Overførsel, konto nr. 123"]},
                      {"transaction_amount":{"amount":"1","currency":"DKK"},"credit_debit_indicator":"DBIT",
                       "remittance_information":["OVERFØRSEL, KONTO NR. 456"]},
                      {"transaction_amount":{"amount":"2","currency":"DKK"},"credit_debit_indicator":"CRDT",
                       "remittance_information":["Shop"]}]}"""))
                    .addProviderResponsePages(page("b", 0, "{\"transactions\":[]}"))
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
            assertThat(first.getTransactionIdsList()).containsExactly("ref-1");
            assertThat(first.getTransactionReferences(0).getPageOrder()).isEqualTo(4);
            assertThat(first.getTransactionReferences(0).getAccountId()).isEqualTo("a");
            assertThat(first.getTransactionReferences(0).getEntryReference()).isEqualTo("ref-1");
            var fallback = result.getFlags(1);
            assertThat(fallback.getTransactionIdsList()).isEmpty();
            assertThat(fallback.getTransactionReferences(0).hasEntryReference()).isFalse();
            assertThat(fallback.getTransactionReferences(0).getTransactionIndex()).isEqualTo(1);
            assertThat(client.analyseTransactions(request().build()).getFlagsCount()).isZero();
        } finally { channel.shutdownNow(); }
    }

    @Test
    void rejectsUnsupportedProviderAndMalformedPages() {
        ManagedChannel channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        try {
            var client = TransactionAnalysisServiceGrpc.newBlockingStub(channel);
            assertInvalid(() -> client.analyseTransactions(request().setProviderName("Other").build()));
            assertInvalid(() -> client.analyseTransactions(request().addProviderResponsePages(page("a", 0, "{secret")).build()));
            assertInvalid(() -> client.analyseTransactions(request().addProviderResponsePages(page("a", -1, "{}" )).build()));
        } finally { channel.shutdownNow(); }
    }

    private static void assertInvalid(Runnable call) {
        assertThatThrownBy(call::run).isInstanceOfSatisfying(StatusRuntimeException.class, e -> {
            assertThat(e.getStatus().getCode()).isEqualTo(Status.Code.INVALID_ARGUMENT);
            assertThat(e.getStatus().getDescription()).doesNotContain("secret");
        });
    }

    private static AnalysisRequest.Builder request() {
        return AnalysisRequest.newBuilder().setAnalysisId("analysis-1").setProviderName("Enable Banking");
    }

    private static ProviderResponsePage page(String account, int order, String json) {
        return ProviderResponsePage.newBuilder().setAccountId(account).setPageOrder(order).setRawJson(json).build();
    }
}
