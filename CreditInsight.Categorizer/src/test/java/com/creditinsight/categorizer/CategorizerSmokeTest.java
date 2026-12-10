package com.creditinsight.categorizer;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.categorization.v1.*;
import io.grpc.ManagedChannelBuilder;
import io.grpc.health.v1.HealthCheckRequest;
import io.grpc.health.v1.HealthCheckResponse.ServingStatus;
import io.grpc.health.v1.HealthGrpc;
import java.util.concurrent.TimeUnit;
import org.junit.jupiter.api.Test;
import org.springframework.boot.grpc.test.autoconfigure.LocalGrpcServerPort;
import org.springframework.boot.test.context.SpringBootTest;

@SpringBootTest(properties = "spring.grpc.server.port=0")
class CategorizerSmokeTest {
    @LocalGrpcServerPort
    private int port;

    @Test
    void reportsHealthyAndReturnsUnknownForEachDescriptor() {
        var channel = ManagedChannelBuilder.forAddress("localhost", port).usePlaintext().build();
        try {
            var health = HealthGrpc.newBlockingStub(channel).withDeadlineAfter(5, TimeUnit.SECONDS)
                    .check(HealthCheckRequest.getDefaultInstance());
            assertThat(health.getStatus()).isEqualTo(ServingStatus.SERVING);
            var request = CategorizeMerchantsRequest.newBuilder()
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("first").setText("Shop"))
                    .addDescriptors(MerchantDescriptor.newBuilder().setDescriptorId("second").setText("Cafe"))
                    .build();
            var response = MerchantCategorizationServiceGrpc.newBlockingStub(channel)
                    .withDeadlineAfter(5, TimeUnit.SECONDS).categorizeMerchants(request);
            assertThat(response.getResultsList()).containsExactlyInAnyOrder(
                    MerchantCategory.newBuilder().setDescriptorId("first").setCategory(Category.CATEGORY_UNKNOWN)
                            .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN).build(),
                    MerchantCategory.newBuilder().setDescriptorId("second").setCategory(Category.CATEGORY_UNKNOWN)
                            .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN).build());
        } finally {
            channel.shutdownNow();
        }
    }
}
