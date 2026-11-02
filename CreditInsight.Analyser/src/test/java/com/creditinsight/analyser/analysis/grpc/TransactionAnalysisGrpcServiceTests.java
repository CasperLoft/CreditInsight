package com.creditinsight.analyser.analysis.grpc;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;
import static org.mockito.ArgumentMatchers.any;
import static org.mockito.BDDMockito.given;
import static org.mockito.BDDMockito.then;
import static org.mockito.Mockito.never;

import com.creditinsight.analyser.analysis.TransactionAnalyser;
import com.creditinsight.analysis.v1.AnalysisFlag;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.AnalysisResult;
import com.creditinsight.analysis.v1.AnalysisStatus;
import com.creditinsight.analysis.v1.FlagSeverity;
import com.creditinsight.analysis.v1.ProviderResponsePage;
import com.creditinsight.analysis.v1.TransactionAnalysisServiceGrpc;
import com.creditinsight.analysis.v1.TransactionAnalysisServiceGrpc.TransactionAnalysisServiceBlockingStub;
import io.grpc.ManagedChannel;
import io.grpc.ManagedChannelBuilder;
import io.grpc.Status;
import io.grpc.StatusRuntimeException;
import org.junit.jupiter.api.AfterEach;
import org.junit.jupiter.api.BeforeEach;
import org.junit.jupiter.api.Test;
import org.springframework.boot.grpc.test.autoconfigure.LocalGrpcServerPort;
import org.springframework.boot.test.context.SpringBootTest;
import org.springframework.test.context.bean.override.mockito.MockitoBean;

@SpringBootTest(properties = "spring.grpc.server.port=0")
class TransactionAnalysisGrpcServiceTests {

    private static final String ANALYSIS_ID = "3f2b8c1e-7a4d-4e9b-9c2a-1d5e6f7a8b9c";

    @LocalGrpcServerPort
    private int port;

    @MockitoBean
    private TransactionAnalyser analyser;

    private ManagedChannel channel;
    private TransactionAnalysisServiceBlockingStub client;

    @BeforeEach
    void connect() {
        channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        client = TransactionAnalysisServiceGrpc.newBlockingStub(channel);
    }

    @AfterEach
    void disconnect() {
        channel.shutdownNow();
    }

    @Test
    void passesRequestToAnalyserAndReturnsItsResult() {
        AnalysisRequest request = validRequest();
        AnalysisResult expected = AnalysisResult.newBuilder()
                .setAnalysisId(ANALYSIS_ID)
                .setStatus(AnalysisStatus.ANALYSIS_STATUS_COMPLETED)
                .addFlags(AnalysisFlag.newBuilder()
                        .setRuleId("TEST_RULE")
                        .setExplanation("Raised by the test.")
                        .setSeverity(FlagSeverity.FLAG_SEVERITY_LOW)
                        .addTransactionIds("tx-1"))
                .build();
        given(analyser.analyse(request)).willReturn(expected);

        AnalysisResult result = client.analyseTransactions(request);

        assertThat(result).isEqualTo(expected);
    }

    @Test
    void passesRequestWithoutPagesToAnalyser() {
        AnalysisRequest request = validRequest().toBuilder().clearProviderResponsePages().build();
        AnalysisResult expected = AnalysisResult.newBuilder()
                .setAnalysisId(ANALYSIS_ID)
                .setStatus(AnalysisStatus.ANALYSIS_STATUS_INSUFFICIENT_DATA)
                .build();
        given(analyser.analyse(request)).willReturn(expected);

        assertThat(client.analyseTransactions(request)).isEqualTo(expected);
    }

    @Test
    void rejectsRequestWithoutAnalysisIdWithoutCallingAnalyser() {
        assertInvalidArgument(validRequest().toBuilder().clearAnalysisId().build());
    }

    @Test
    void rejectsRequestWithoutProviderNameWithoutCallingAnalyser() {
        assertInvalidArgument(validRequest().toBuilder().clearProviderName().build());
    }

    private void assertInvalidArgument(AnalysisRequest request) {
        assertThatThrownBy(() -> client.analyseTransactions(request))
                .isInstanceOfSatisfying(StatusRuntimeException.class,
                        e -> assertThat(e.getStatus().getCode()).isEqualTo(Status.Code.INVALID_ARGUMENT));
        then(analyser).should(never()).analyse(any());
    }

    private static AnalysisRequest validRequest() {
        return AnalysisRequest.newBuilder()
                .setAnalysisId(ANALYSIS_ID)
                .setProviderName("Enable Banking")
                .setProviderSessionJson("{\"session_id\":\"session-1\",\"accounts\":[\"account-1\"]}")
                .addProviderResponsePages(ProviderResponsePage.newBuilder()
                        .setAccountId("account-1")
                        .setPageOrder(0)
                        .setRawJson("{\"transactions\":[]}"))
                .build();
    }
}
