package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.categorization.KeywordCategorizer;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.rules.DebtCollectionRule;
import com.creditinsight.analyser.analysis.rules.GamblingRule;
import com.creditinsight.analyser.analysis.rules.GamblingThresholds;
import com.creditinsight.analyser.analysis.rules.BudgetThresholds;
import io.grpc.Status;
import com.creditinsight.counterparties.v1.CategorizeMerchantsResponse;
import com.creditinsight.counterparties.v1.CategorySource;
import com.creditinsight.counterparties.v1.MerchantCategory;
import com.creditinsight.counterparties.v1.MerchantLabel;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.FlagSeverity;
import com.creditinsight.analysis.v1.Transaction;
import com.creditinsight.analysis.v1.TransactionDirection;
import com.creditinsight.analysis.v1.TransactionCategorySource;
import com.creditinsight.counterparties.v1.AiTransactionSuggestion;
import java.util.List;
import org.junit.jupiter.api.Test;

class GrpcTransactionAnalyserTest {
    // A Counterparties service that completes without recognizing any merchant.
    private static final CounterpartiesClient NO_LABELS = new CounterpartiesClient(false, request -> {
        var response = CategorizeMerchantsResponse.newBuilder().setIncomplete(false);
        for (var descriptor : request.getDescriptorsList()) {
            var result = MerchantCategory.newBuilder().setDescriptorId(descriptor.getDescriptorId())
                    .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN)
                    .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
            if (descriptor.hasMerchantCategoryCode()) result.setMerchantCategoryCode(descriptor.getMerchantCategoryCode());
            response.addResults(result);
        }
        return response.build();
    });

    @Test
    void mapsSeverityAndEveryTransactionIdOfAFlagToTheContract() {
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(
                txs -> txs.stream().map(t -> new CategorizedTransaction(t, Category.DEBT_COLLECTION)).toList(),
                List.of(new DebtCollectionRule())), NO_LABELS);

        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("tx-1")).addTransactions(transaction("tx-2")).build());

        assertThat(result.getFlagsList()).singleElement().satisfies(flag -> {
            assertThat(flag.getRuleId()).isEqualTo("DEBT_COLLECTION");
            assertThat(flag.getSeverity()).isEqualTo(FlagSeverity.FLAG_SEVERITY_HIGH);
            assertThat(flag.getTransactionIdsList()).containsExactly("tx-1", "tx-2");
        });
    }

    @Test
    void appliesAiAfterExistingRulesAndReportsTheSourceUsed() {
        var counterparties = new CounterpartiesClient(true, request -> {
            assertThat(request.getAllowedTransactionCategoriesList()).contains("GAMBLING_WINNINGS", "INCOME_SALARY");
            assertThat(request.getDescriptors(0).getDescription()).isEqualTo("LØN SYNTHETIC EMPLOYER");
            assertThat(request.getDescriptors(0).getDirection())
                    .isEqualTo(com.creditinsight.counterparties.v1.PaymentDirection.PAYMENT_DIRECTION_CREDIT);
            var response = CategorizeMerchantsResponse.newBuilder().setIncomplete(false);
            for (var descriptor : request.getDescriptorsList()) {
                var id = descriptor.getDescriptorId();
                var result = MerchantCategory.newBuilder().setDescriptorId(id);
                if (descriptor.hasMerchantCategoryCode()) result.setMerchantCategoryCode(descriptor.getMerchantCategoryCode());
                String suggestion = switch (id) {
                    case "salary", "bad-direction" -> "GAMBLING_WINNINGS";
                    case "bet-stake" -> "GAMBLING";
                    case "transfer-out", "transfer-in", "unmatched" -> "TRANSFER_OWN_ACCOUNT";
                    case "subscription", "groceries" -> "SUBSCRIPTION";
                    default -> "OUTSIDE_TAXONOMY";
                };
                if (id.equals("groceries"))
                    result.setMerchantLabel(MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER)
                            .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_MCC);
                result.setAiTransactionSuggestion(AiTransactionSuggestion.newBuilder()
                        .setCategory(suggestion).setExplanation("Synthetic suggestion."));
                response.addResults(result);
            }
            response.addClaudeCalls(com.creditinsight.counterparties.v1.ClaudeCallDiagnostic.newBuilder()
                    .setRequestBody("synthetic request").setResponseBody("synthetic response"));
            return response.build();
        });
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(new KeywordCategorizer(),
                List.of(new GamblingRule(GamblingThresholds.PROVISIONAL, BudgetThresholds.PROVISIONAL))), counterparties);
        var credit = TransactionDirection.TRANSACTION_DIRECTION_CREDIT;
        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("comparison").setAiFallbackEnabled(true)
                .addTransactions(transaction("salary").setDirection(credit)
                        .addRemittanceInformation("LØN").addRemittanceInformation("SYNTHETIC EMPLOYER"))
                .addTransactions(transaction("subscription"))
                .addTransactions(transaction("groceries").setMerchantCategoryCode("5411"))
                .addTransactions(transaction("bet-stake"))
                .addTransactions(transaction("bad-direction"))
                .addTransactions(transaction("other"))
                .addTransactions(transaction("transfer-out").setBookingDate("2026-10-01").addRemittanceInformation("Overført"))
                .addTransactions(transaction("transfer-in").setAccountId("account-b").setBookingDate("2026-10-01")
                        .setDirection(credit).addRemittanceInformation("Overført"))
                .addTransactions(transaction("unmatched").setBookingDate("2026-10-10").addRemittanceInformation("Overført"))
                .build());

        assertThat(result.getClaudeCallsList()).singleElement().satisfies(call -> {
            assertThat(call.getRequestBody()).isEqualTo("synthetic request");
            assertThat(call.getResponseBody()).isEqualTo("synthetic response");
        });
        assertThat(result.getTransactionCategoriesList()).extracting(c -> c.getCategoryUsed()).containsExactly(
                "INCOME_SALARY", "SUBSCRIPTION", "GROCERIES", "GAMBLING", "UNKNOWN", "UNKNOWN",
                "TRANSFER_OWN_ACCOUNT", "TRANSFER_OWN_ACCOUNT", "UNKNOWN");
        assertThat(result.getTransactionCategoriesList()).extracting(c -> c.getCategorySource()).containsExactly(
                TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_RULE, TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_AI,
                TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_MCC, TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_AI,
                TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_UNKNOWN, TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_UNKNOWN,
                TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_RULE, TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_RULE,
                TransactionCategorySource.TRANSACTION_CATEGORY_SOURCE_UNKNOWN);
        assertThat(result.getTransactionCategories(0).getAiSuggestion().getCategory()).isEqualTo("GAMBLING_WINNINGS");
        assertThat(result.getTransactionCategories(5).hasAiSuggestion()).isFalse();
        var totals = result.getSummary().getCurrencyTotals(0);
        assertThat(totals.getIncomeMinor()).isEqualTo(100);
        assertThat(totals.getFixedCostsMinor()).isEqualTo(100);
        assertThat(result.getFlagsList()).singleElement().satisfies(flag -> {
            assertThat(flag.getRuleId()).isEqualTo("GAMBLING");
            assertThat(flag.getTransactionIdsList()).containsExactly("bet-stake");
        });
    }

    private static Transaction.Builder transaction(String id) {
        return Transaction.newBuilder().setTransactionId(id).setAccountId("account-a").setAmountMinor(100)
                .setCurrency("DKK").setDirection(TransactionDirection.TRANSACTION_DIRECTION_DEBIT);
    }

    @Test
    void mapsTheBudgetOfEachCurrencyToItsTotal() {
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(
                txs -> txs.stream().map(t -> new CategorizedTransaction(t, switch (t.transactionId()) {
                    case "salary" -> Category.INCOME_SALARY;
                    case "rent" -> Category.HOUSING_RENT;
                    default -> Category.GROCERIES;
                })).toList(),
                List.of()), NO_LABELS);

        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("salary").setDirection(TransactionDirection.TRANSACTION_DIRECTION_CREDIT)
                        .setAmountMinor(3_000_000))
                .addTransactions(transaction("rent").setAmountMinor(1_000_000))
                .addTransactions(transaction("food").setAmountMinor(500_000)).build());

        var total = result.getSummary().getCurrencyTotals(0);
        assertThat(total.getIncomeMinor()).isEqualTo(3_000_000);
        assertThat(total.getFixedCostsMinor()).isEqualTo(1_000_000);
        assertThat(total.getVariableSpendingMinor()).isEqualTo(500_000);
        assertThat(total.getDisposableMinor()).isEqualTo(2_000_000);
        assertThat(total.getRemainingMinor()).isEqualTo(1_500_000);
    }

    @Test
    void groupsACurrencyCodeRegardlessOfCase() {
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(
                txs -> txs.stream().map(t -> new CategorizedTransaction(t,
                        t.transactionId().equals("salary") ? Category.INCOME_SALARY : Category.HOUSING_RENT)).toList(),
                List.of()), NO_LABELS);

        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("salary").setCurrency("dkk")
                        .setDirection(TransactionDirection.TRANSACTION_DIRECTION_CREDIT).setAmountMinor(3_000_000))
                .addTransactions(transaction("rent").setAmountMinor(1_000_000)).build());

        assertThat(result.getSummary().getCurrencyTotalsList()).singleElement().satisfies(total -> {
            assertThat(total.getCurrency()).isEqualTo("DKK");
            assertThat(total.getIncomeMinor()).isEqualTo(3_000_000);
            assertThat(total.getFixedCostsMinor()).isEqualTo(1_000_000);
        });
    }

    @Test
    void saysInTheFlagsWhenTheCounterpartiesServiceIsUnavailable() {
        var unavailable = new CounterpartiesClient(false, request -> {
            throw Status.UNAVAILABLE.asRuntimeException();
        });
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(
                txs -> txs.stream().map(t -> new CategorizedTransaction(t, Category.DEBT_COLLECTION)).toList(),
                List.of(new DebtCollectionRule())), unavailable);

        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("tx-1").setMerchantCategoryCode("7995")).build());

        assertThat(result.getFlagsList()).extracting(f -> f.getRuleId())
                .containsExactly("DEBT_COLLECTION", "CATEGORIZATION_INCOMPLETE");
        assertThat(result.getFlags(1)).satisfies(flag -> {
            assertThat(flag.getSeverity()).isEqualTo(FlagSeverity.FLAG_SEVERITY_MEDIUM);
            assertThat(flag.getExplanation()).contains("Gambling, debt collection and cash withdrawals may be missing");
            assertThat(flag.getReason()).contains("was unavailable");
            assertThat(flag.getTransactionIdsList()).isEmpty();
        });
    }

    @Test
    void saysInTheFlagsWhenCategorizationIsIncomplete() {
        assertThat(GrpcTransactionAnalyser.categorizationIncomplete(
                com.creditinsight.analysis.v1.CategorizationStatus.CATEGORIZATION_STATUS_INCOMPLETE))
                .hasValueSatisfying(flag -> assertThat(flag.reason()).contains("returned an incomplete result"));
        assertThat(GrpcTransactionAnalyser.categorizationIncomplete(
                com.creditinsight.analysis.v1.CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE)).isEmpty();
    }

    @Test
    void categorizesFromTheCounterpartiesMerchantLabelBeforeRunningRules() {
        var counterparties = new CounterpartiesClient(false, request -> {
            var response = CategorizeMerchantsResponse.newBuilder().setIncomplete(false);
            for (var descriptor : request.getDescriptorsList()) {
                response.addResults(MerchantCategory.newBuilder().setDescriptorId(descriptor.getDescriptorId())
                        .setMerchantCategoryCode(descriptor.getMerchantCategoryCode())
                        .setSource(CategorySource.CATEGORY_SOURCE_MCC)
                        .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_GAMBLING_OPERATOR)
                        .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_MCC));
            }
            return response.build();
        });
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(new KeywordCategorizer(),
                List.of(new GamblingRule(GamblingThresholds.PROVISIONAL, BudgetThresholds.PROVISIONAL))), counterparties);

        // The text names no operator: only the MCC makes this gambling.
        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("stake").setMerchantCategoryCode("7995").setCounterparty("Synthetic Merchant")
                        .setBookingDate("2026-10-01"))
                .build());

        assertThat(result.getFlagsList()).singleElement().satisfies(flag -> {
            assertThat(flag.getRuleId()).isEqualTo("GAMBLING");
            assertThat(flag.getTransactionIdsList()).containsExactly("stake");
        });
    }
}
