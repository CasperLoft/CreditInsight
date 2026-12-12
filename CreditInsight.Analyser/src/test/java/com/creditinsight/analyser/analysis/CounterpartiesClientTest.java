package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.*;
import com.creditinsight.analyser.analysis.model.*;
import com.creditinsight.analysis.v1.CategorizationStatus;
import com.creditinsight.counterparties.v1.*;
import io.grpc.Status;
import java.util.List;
import org.junit.jupiter.api.Test;

class CounterpartiesClientTest {
    private static Transaction tx(String id, String mcc) {
        return new Transaction(id, "account", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, "Synthetic Shop", List.of(), mcc, null);
    }
    private static MerchantCategory result(MerchantDescriptor descriptor) {
        var b = MerchantCategory.newBuilder().setDescriptorId(descriptor.getDescriptorId())
                .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN).setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
        if (descriptor.hasMerchantCategoryCode()) b.setMerchantCategoryCode(descriptor.getMerchantCategoryCode());
        return b.build();
    }

    @Test void joinsReorderedResultsAndRetainsMccAndUnknownStatus() {
        var client = new CounterpartiesClient(false, request -> {
            assertThat(request.getAiFallbackEnabled()).isFalse();
            assertThat(request.getDescriptors(0).getText()).isEmpty();
            assertThat(request.getDescriptors(0).hasMerchantCategoryCode()).isTrue();
            assertThat(request.getDescriptors(1).hasMerchantCategoryCode()).isFalse();
            var known = result(request.getDescriptors(0)).toBuilder().setSource(CategorySource.CATEGORY_SOURCE_MCC)
                    .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER)
                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_MCC).build();
            return CategorizeMerchantsResponse.newBuilder().addResults(result(request.getDescriptors(1))).addResults(known).build();
        });
        var batch = client.categorize(List.of(tx("a", "5411"), tx("b", null)), true);
        assertThat(batch.status()).isEqualTo(CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED);
        assertThat(batch.categories().get("a").getMerchantCategoryCode()).isEqualTo("5411");
        assertThat(batch.categories().get("a").getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
        assertThat(batch.categories().get("b").getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
    }

    @Test void syntheticTextRequiresBothOptInsAndPresenceIsPreserved() {
        var client = new CounterpartiesClient(true, request -> {
            assertThat(request.getAiFallbackEnabled()).isTrue();
            assertThat(request.getDescriptors(0).getText()).isEqualTo("Synthetic Shop");
            assertThat(request.getDescriptors(0).hasMerchantCategoryCode()).isTrue();
            assertThat(request.getDescriptors(0).getMerchantCategoryCode()).isEmpty();
            return CategorizeMerchantsResponse.newBuilder().addResults(result(request.getDescriptors(0))).setIncomplete(true).build();
        });
        assertThat(client.categorize(List.of(tx("a", "")), true).status()).isEqualTo(CategorizationStatus.CATEGORIZATION_STATUS_INCOMPLETE);
        var ordinary = new CounterpartiesClient(true, request -> {
            assertThat(request.getAiFallbackEnabled()).isFalse();
            assertThat(request.getDescriptors(0).getText()).isEmpty();
            return CategorizeMerchantsResponse.newBuilder().addResults(result(request.getDescriptors(0))).setIncomplete(false).build();
        });
        assertThat(ordinary.categorize(List.of(tx("a", null)), false).status()).isEqualTo(CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE);
    }

    @Test void invalidResponsesAndTransportFailureBecomeUnknownWithoutLosingOriginalMcc() {
        var invalid = new CounterpartiesClient(false, request -> CategorizeMerchantsResponse.newBuilder()
                .addResults(result(request.getDescriptors(0))).addResults(result(request.getDescriptors(0))).setIncomplete(false).build());
        var batch = invalid.categorize(List.of(tx("a", "7995"), tx("b", null)), false);
        assertThat(batch.status()).isEqualTo(CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED);
        assertThat(batch.categories().get("a").getMerchantCategoryCode()).isEqualTo("7995");
        assertThat(batch.categories().get("a").getSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_UNKNOWN);
        var failed = new CounterpartiesClient(false, request -> { throw Status.UNAVAILABLE.asRuntimeException(); });
        assertThat(failed.categorize(List.of(tx("a", null)), false).status()).isEqualTo(CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED);
        assertThatThrownBy(() -> failed.categorize(List.of(tx("a", null), tx("a", null)), false)).isInstanceOf(IllegalArgumentException.class);
    }
}
