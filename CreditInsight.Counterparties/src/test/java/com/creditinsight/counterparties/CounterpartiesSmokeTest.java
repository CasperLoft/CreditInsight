package com.creditinsight.counterparties;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.counterparties.v1.CategorizeMerchantsRequest;
import com.creditinsight.counterparties.v1.CategorySource;
import com.creditinsight.counterparties.v1.CounterpartyServiceGrpc;
import com.creditinsight.counterparties.v1.MerchantCategory;
import com.creditinsight.counterparties.v1.MerchantDescriptor;
import com.creditinsight.counterparties.v1.MerchantLabel;
import com.creditinsight.counterparties.v1.VisaMccMatch;
import io.grpc.ManagedChannelBuilder;
import io.grpc.health.v1.HealthCheckRequest;
import io.grpc.health.v1.HealthCheckResponse.ServingStatus;
import io.grpc.health.v1.HealthGrpc;
import java.util.concurrent.TimeUnit;
import org.junit.jupiter.api.Test;
import org.springframework.boot.grpc.test.autoconfigure.LocalGrpcServerPort;
import org.springframework.boot.test.context.SpringBootTest;

@SpringBootTest(properties = {"spring.grpc.server.port=0", "counterparties.ai.api-key=", "counterparties.ai.model="})
class CounterpartiesSmokeTest {
    @LocalGrpcServerPort
    private int port;

    @Test
    void reportsHealthyAndReturnsVisaEvidenceAndMerchantLabels() {
        var channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        try {
            var health = HealthGrpc.newBlockingStub(channel).withDeadlineAfter(5, TimeUnit.SECONDS)
                    .check(HealthCheckRequest.getDefaultInstance());
            assertThat(health.getStatus()).isEqualTo(ServingStatus.SERVING);
            var request = CategorizeMerchantsRequest.newBuilder()
                    .setAiFallbackEnabled(true)
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("grocer")
                            .setMerchantCategoryCode("5411"))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("bank")
                            .setText("Bank").setMerchantCategoryCode("6012"))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("leading-zero")
                            .setMerchantCategoryCode("0742"))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("omitted").setText("Shop"))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("empty")
                            .setMerchantCategoryCode(""))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("malformed")
                            .setMerchantCategoryCode(" 5411 "))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("unlisted")
                            .setMerchantCategoryCode("0000"))
                    .build();
            var response = CounterpartyServiceGrpc.newBlockingStub(channel)
                    .withDeadlineAfter(5, TimeUnit.SECONDS).categorizeMerchants(request);
            assertThat(response.hasIncomplete()).isTrue();
            assertThat(response.getIncomplete()).isTrue();
            assertThat(response.getResultsList()).containsExactlyInAnyOrder(
                    unknownResult("grocer").setMerchantCategoryCode("5411")
                            .setSource(CategorySource.CATEGORY_SOURCE_MCC)
                            .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER)
                            .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_MCC)
                            .setVisaMccMatch(VisaMccMatch.newBuilder()
                                    .setCode("5411")
                                    .setTitle("Grocery Stores and Supermarkets")
                                    .setPdfPage(63)
                                    .setCatalogueEdition("October 2026")).build(),
                    unknownResult("bank").setMerchantCategoryCode("6012")
                            .setSource(CategorySource.CATEGORY_SOURCE_MCC)
                            .setVisaMccMatch(VisaMccMatch.newBuilder()
                                    .setCode("6012")
                                    .setTitle("Financial Institutions – Merchandise, Services, and Debt Repayment")
                                    .setPdfPage(83)
                                    .setCatalogueEdition("October 2026")).build(),
                    unknownResult("leading-zero").setMerchantCategoryCode("0742")
                            .setSource(CategorySource.CATEGORY_SOURCE_MCC)
                            .setVisaMccMatch(VisaMccMatch.newBuilder()
                                    .setCode("0742")
                                    .setTitle("Veterinary Services")
                                    .setPdfPage(27)
                                    .setCatalogueEdition("October 2026")).build(),
                    unknownResult("omitted").build(),
                    unknownResult("empty").setMerchantCategoryCode("").build(),
                    unknownResult("malformed").setMerchantCategoryCode(" 5411 ").build(),
                    unknownResult("unlisted").setMerchantCategoryCode("0000").build());
        } finally {
            channel.shutdownNow();
        }
    }

    private static MerchantCategory.Builder unknownResult(String descriptorId) {
        return MerchantCategory.newBuilder()
                .setDescriptorId(descriptorId)
                .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN)
                .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
    }
}
