package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;
import com.creditinsight.analysis.v1.*;
import com.creditinsight.counterparties.v1.*;
import java.time.Duration;
import java.util.List;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.condition.EnabledIfEnvironmentVariable;

/** Run against a local Counterparties service started without provider credentials. All data is synthetic. */
@EnabledIfEnvironmentVariable(named = "COUNTERPARTIES_INTEGRATION_ADDRESS", matches = ".+")
class CounterpartiesIntegrationTest {
    @Test void preservesMccMatchesAndUnknownsWhenAiIsUnavailable() {
        var client = new CounterpartiesClient(System.getenv("COUNTERPARTIES_INTEGRATION_ADDRESS"), Duration.ofSeconds(5), true);
        try {
            var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(new com.creditinsight.analyser.analysis.categorization.KeywordCategorizer(), List.of()), client);
            var response = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis")
                    .setSyntheticMerchantData(true)
                    .addTransactions(tx("known").setMerchantCategoryCode("7995"))
                    .addTransactions(tx("missing"))
                    .addTransactions(tx("unmapped").setMerchantCategoryCode("6012"))
                    .addTransactions(tx("blank").setMerchantCategoryCode(""))
                    .build());
            assertThat(response.getCategorizationStatus()).isEqualTo(CategorizationStatus.CATEGORIZATION_STATUS_INCOMPLETE);
            assertThat(response.getMerchantCategoriesCount()).isEqualTo(4);
            var known = response.getMerchantCategories(0);
            assertThat(known.getDescriptorId()).isEqualTo("known");
            assertThat(known.getMerchantCategoryCode()).isEqualTo("7995");
            assertThat(known.getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_GAMBLING_OPERATOR);
            assertThat(known.getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
            assertThat(response.getMerchantCategories(1).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
            assertThat(response.getMerchantCategories(1).hasMerchantCategoryCode()).isFalse();
            assertThat(response.getMerchantCategories(2).getSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
            assertThat(response.getMerchantCategories(2).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
            assertThat(response.getMerchantCategories(3).hasMerchantCategoryCode()).isTrue();
            assertThat(response.getMerchantCategories(3).getMerchantCategoryCode()).isEmpty();
        } finally { client.destroy(); }
    }

    private static Transaction.Builder tx(String id) {
        return Transaction.newBuilder().setTransactionId(id).setAccountId("synthetic-account")
                .setAmountMinor(100).setCurrency("DKK").setDirection(TransactionDirection.TRANSACTION_DIRECTION_DEBIT)
                .setCounterparty("Synthetic Merchant");
    }
}
