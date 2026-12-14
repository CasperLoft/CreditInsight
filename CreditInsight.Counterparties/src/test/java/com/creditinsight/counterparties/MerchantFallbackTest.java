package com.creditinsight.counterparties;

import static org.assertj.core.api.Assertions.assertThat;
import com.creditinsight.counterparties.v1.*;
import io.grpc.Context;
import io.grpc.Deadline;
import io.grpc.stub.StreamObserver;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicReference;
import org.junit.jupiter.api.Test;

class MerchantFallbackTest {
    private static MerchantDescriptor.Builder item(String id, String text) { return MerchantDescriptor.newBuilder().setDescriptorId(id).setText(text); }
    private static MerchantLabelProvider.Suggestion good() { return new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_GROCERY_RETAILER", "high", "A grocery store"); }
    private CategorizeMerchantsResponse run(MerchantLabelProvider provider, Duration timeout, MerchantDescriptor... items) {
        return run(true, provider, timeout, items);
    }
    private CategorizeMerchantsResponse run(boolean enabled, MerchantLabelProvider provider, Duration timeout, MerchantDescriptor... items) {
        return run(provider, timeout,
                CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(enabled).addAllDescriptors(List.of(items)).build());
    }

    private CategorizeMerchantsResponse run(MerchantLabelProvider provider, Duration timeout, CategorizeMerchantsRequest request) {
        var result = new AtomicReference<CategorizeMerchantsResponse>();
        new CounterpartyGrpcService(new MccCategoryLookup(), provider, timeout).categorizeMerchants(request, new StreamObserver<>() {
                    public void onNext(CategorizeMerchantsResponse value) { result.set(value); }
                    public void onError(Throwable error) { throw new AssertionError(error); }
                    public void onCompleted() { }
                });
        return result.get();
    }
    @Test void diagnosticsMapDeduplicatedInputsAndIndependentDecisions() {
        MerchantLabelProvider provider = new MerchantLabelProvider() {
            public List<Suggestion> classify(List<Input> inputs, List<String> categories, Duration timeout) { throw new AssertionError(); }
            public List<Suggestion> classifyWithDiagnostics(List<Input> inputs, List<String> categories, Duration timeout,
                    java.util.function.Consumer<ClaudeCallDiagnostic> observer) {
                observer.accept(ClaudeCallDiagnostic.newBuilder().setRequestBody("synthetic request").setResponseBody("synthetic response").build());
                return List.of(new Suggestion("MERCHANT_LABEL_GROCERY_RETAILER", "high", "shop", "GROCERIES", "low", "uncertain"));
            }
        };
        var request = CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(true)
                .addAllowedTransactionCategories("GROCERIES")
                .addDescriptors(item("one", "Shop").setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT))
                .addDescriptors(item("two", "Shop").setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT)).build();
        var call = run(provider, Duration.ofSeconds(1), request).getClaudeCalls(0);
        assertThat(call.getRequestBody()).isEqualTo("synthetic request");
        assertThat(call.getInputs(0).getTransactionIdsList()).containsExactly("one", "two");
        assertThat(call.getInputs(0).getMerchantDecision()).isEqualTo("accepted");
        assertThat(call.getInputs(0).getCategoryDecision()).isEqualTo("rejected_low_confidence");
    }
    @Test void disabledFallbackDoesNotCallProviderOrMarkUnknownItemsIncomplete() {
        var result = run(false, (inputs, categories, timeout) -> { throw new AssertionError("must not call"); }, Duration.ofSeconds(1),
                item("mapped", "shop").setMerchantCategoryCode("5411").build(),
                item("unmapped", "shop").setMerchantCategoryCode("6012").build(),
                item("unlisted", "shop").setMerchantCategoryCode("0000").build(),
                item("missing", "shop").build());
        assertThat(result.getIncomplete()).isFalse();
        assertThat(result.getResults(0).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
        assertThat(result.getResults(1).getVisaMccMatch().getCode()).isEqualTo("6012");
        assertThat(result.getResultsList().subList(1, 4)).allMatch(r -> r.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN);
    }
    @Test void mixedBatchSendsOnlySanitizedUnresolvedMerchants() {
        var seen = new AtomicReference<List<String>>();
        var result = run((inputs, categories, timeout) -> { seen.set(inputs.stream().map(MerchantLabelProvider.Input::merchant).toList()); return List.of(good(), good()); }, Duration.ofSeconds(1),
                item("mcc", "do not send").setMerchantCategoryCode("5411").build(),
                item("a", "  Fresh! SHOP 12345 ").build(), item("b", "fresh shop").build(),
                item("blank", "secret").setMerchantCategoryCode("").build(),
                item("bad", "secret").setMerchantCategoryCode("x").build(),
                item("unlisted", "secret").setMerchantCategoryCode("0000").build(),
                item("unmapped", "secret").setMerchantCategoryCode("6012").build());
        assertThat(seen.get()).containsExactly("fresh shop", "secret");
        assertThat(result.hasIncomplete()).isTrue();
        assertThat(result.getIncomplete()).isFalse();
        assertThat(result.getResults(0).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
        assertThat(result.getResults(1).getDescriptorId()).isEqualTo("a");
        assertThat(result.getResults(2).getDescriptorId()).isEqualTo("b");
        for (int i : List.of(1, 2, 5, 6)) {
            assertThat(result.getResults(i).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_AI);
            assertThat(result.getResults(i).getExplanation()).isEqualTo("A grocery store");
        }
        for (int i : List.of(3, 4)) assertThat(result.getResults(i).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
        assertThat(result.getResults(5).getMerchantCategoryCode()).isEqualTo("0000");
        assertThat(result.getResults(6).getMerchantCategoryCode()).isEqualTo("6012");
        assertThat(result.getResults(6).getVisaMccMatch().getTitle()).contains("Financial Institutions");
    }
    @Test void unsafeOrEmptyTextIsNotSent() {
        var result = run((inputs, categories, timeout) -> { throw new AssertionError("must not call"); }, Duration.ofSeconds(1),
                item("email", "person@example.com").setMerchantCategoryCode("6012").build(), item("url", "https://example.com").build(),
                item("digits", "12345").build(), item("long", "a".repeat(257)).build());
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResultsList()).allMatch(r -> r.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN);
    }
    @Test void invalidMissingAndUncertainResponsesStayUnknown() {
        var bad = Arrays.asList(new MerchantLabelProvider.Suggestion("MADE_UP", "high", "x"),
                new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_FOOD_SERVICE", "low", "x"),
                new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_FOOD_SERVICE", "high", ""), null);
        var result = run((inputs, categories, timeout) -> bad, Duration.ofSeconds(1), item("1", "one").build(), item("2", "two").build(), item("3", "three").build(), item("4", "four").build());
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResultsList()).allMatch(r -> r.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN);
        var missing = run((inputs, categories, timeout) -> List.of(), Duration.ofSeconds(1), item("1", "one").build());
        assertThat(missing.getIncomplete()).isTrue();
    }
    @Test void providerFailureAndTimeoutPreserveMcc() {
        for (MerchantLabelProvider provider : List.<MerchantLabelProvider>of((inputs, categories, timeout) -> { throw new IllegalStateException("unavailable"); },
                (inputs, categories, timeout) -> { Thread.sleep(1000); return List.of(good()); })) {
            var result = run(provider, Duration.ofMillis(20), item("mcc", "").setMerchantCategoryCode("5411").build(), item("ai", "shop").setMerchantCategoryCode("6012").build());
            assertThat(result.getIncomplete()).isTrue();
            assertThat(result.getResults(0).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER);
            assertThat(result.getResults(1).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
            assertThat(result.getResults(1).getVisaMccMatch().getCode()).isEqualTo("6012");
        }
    }
    @Test void largeRequestsAreSplitAndAFailedBatchDoesNotDiscardOtherResults() {
        var request = CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(true)
                .addAllAllowedTransactionCategories(List.of("GROCERIES", "UNKNOWN"));
        for (char c = 'a'; c <= 'q'; c++) {
            request.addDescriptors(item(String.valueOf(c), "merchant " + c)
                    .setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT));
        }
        var result = run((inputs, categories, timeout) -> {
            assertThat(inputs.size()).isLessThanOrEqualTo(8);
            if (inputs.stream().anyMatch(input -> input.merchant().equals("merchant i")))
                throw new IllegalStateException("synthetic failure");
            return inputs.stream().map(ignored -> new MerchantLabelProvider.Suggestion(
                    "MERCHANT_LABEL_GROCERY_RETAILER", "high", "A grocery store.",
                    "GROCERIES", "high", "A grocery purchase.")).toList();
        }, Duration.ofSeconds(2), request.build());
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResultsList().subList(0, 8)).allMatch(r ->
                r.getMerchantLabelSource() == CategorySource.CATEGORY_SOURCE_AI && r.hasAiTransactionSuggestion());
        assertThat(result.getResultsList().subList(8, 16)).allMatch(r ->
                r.getMerchantLabelSource() == CategorySource.CATEGORY_SOURCE_UNKNOWN && !r.hasAiTransactionSuggestion());
        assertThat(result.getResults(16).getAiTransactionSuggestion().getCategory()).isEqualTo("GROCERIES");
    }

    @Test void classifiesDistinctPaymentsAndValidatesSuggestionsIndependentlyOfMerchantLabels() {
        var payout = item("credit", "Hillside (Sports) GP Ltd").setDescription("BET365 UDBETALING 098765")
                .setDirection(PaymentDirection.PAYMENT_DIRECTION_CREDIT).build();
        var stake = payout.toBuilder().setDescriptorId("debit").setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT).build();
        var stream = item("stream", "").setDescription("MONTHLY STREAMING PLAN")
                .setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT).build();
        var filtered = stream.toBuilder().setDescriptorId("filtered").setDescription("Email me@example.com").build();
        var invalid = stream.toBuilder().setDescriptorId("invalid").setText("Synthetic Shop").setDescription("Other")
                .build();
        var low = invalid.toBuilder().setDescriptorId("low").setDescription("Uncertain").build();
        var mcc = stream.toBuilder().setDescriptorId("mapped").setMerchantCategoryCode("5411").build();
        var request = CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(true)
                .addAllAllowedTransactionCategories(List.of("GAMBLING", "GAMBLING_WINNINGS", "SUBSCRIPTION", "UNKNOWN"))
                .addAllDescriptors(List.of(payout, stake, stream, filtered, invalid, low, mcc)).build();
        var result = run((inputs, categories, timeout) -> {
            assertThat(inputs).containsExactly(
                    new MerchantLabelProvider.Input("hillside sports gp ltd", "bet365 udbetaling", "credit", ""),
                    new MerchantLabelProvider.Input("hillside sports gp ltd", "bet365 udbetaling", "debit", ""),
                    new MerchantLabelProvider.Input("", "monthly streaming plan", "debit", ""),
                    new MerchantLabelProvider.Input("synthetic shop", "other", "debit", ""),
                    new MerchantLabelProvider.Input("synthetic shop", "uncertain", "debit", ""));
            assertThat(categories).contains("GAMBLING_WINNINGS", "SUBSCRIPTION");
            return List.of(
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_GAMBLING_OPERATOR", "high", "Operator.",
                            "GAMBLING_WINNINGS", "high", "Credit from a betting operator."),
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_GAMBLING_OPERATOR", "high", "Operator.",
                            "GAMBLING", "high", "Debit to a betting operator."),
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_UNKNOWN", "low", "",
                            "SUBSCRIPTION", "high", "Monthly streaming plan."),
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_GROCERY_RETAILER", "high", "Grocery retailer.",
                            "UNSUPPORTED", "high", "Invalid category."),
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_GROCERY_RETAILER", "high", "Grocery retailer.",
                            "SUBSCRIPTION", "low", "Insufficient evidence."));
        }, Duration.ofSeconds(2), request);
        assertThat(result.getResultsList().subList(0, 3)).extracting(r -> r.getAiTransactionSuggestion().getCategory())
                .containsExactly("GAMBLING_WINNINGS", "GAMBLING", "SUBSCRIPTION");
        assertThat(result.getResults(2).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_UNKNOWN);
        assertThat(result.getResultsList().subList(3, 7)).noneMatch(MerchantCategory::hasAiTransactionSuggestion);
        assertThat(result.getResults(4).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_AI);
        assertThat(result.getResults(5).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_AI);
        assertThat(result.getResults(6).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
    }

    @Test void mappedMerchantsStillReceiveContextSuggestionsAndKeepMccLabels() {
        var request = CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(true)
                .addAllAllowedTransactionCategories(List.of("SUBSCRIPTION", "SHOPPING", "LEISURE_AND_TRAVEL", "UNKNOWN"))
                .addDescriptors(item("stream", "").setMerchantCategoryCode("5815")
                        .setDescription("MONTHLY MUSIC PLAN").setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT))
                .addDescriptors(item("ebook", "").setMerchantCategoryCode("5815")
                        .setDescription("ONE OFF EBOOK").setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT))
                .addDescriptors(item("club", "").setMerchantCategoryCode("7997")
                        .setDescription("DAY PASS").setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT))
                .addDescriptors(item("store", "").setMerchantCategoryCode("5311")
                        .setDirection(PaymentDirection.PAYMENT_DIRECTION_DEBIT))
                .build();
        var response = run((inputs, categories, timeout) -> {
            assertThat(inputs).extracting(MerchantLabelProvider.Input::description)
                    .containsExactly("monthly music plan", "one off ebook", "day pass");
            assertThat(inputs).extracting(MerchantLabelProvider.Input::visaCategory)
                    .containsExactly("Digital Goods Media – Books, Movies, Digital artwork/images, Music",
                            "Digital Goods Media – Books, Movies, Digital artwork/images, Music",
                            "Membership Clubs (Sports, Recreation, Athletic), Country Clubs, and Private Golf Courses");
            return List.of(
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_UNKNOWN", "low", "", "SUBSCRIPTION", "high", "Monthly plan."),
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_UNKNOWN", "low", "", "SHOPPING", "high", "One-off purchase."),
                    new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_UNKNOWN", "low", "", "LEISURE_AND_TRAVEL", "high", "Day pass."));
        }, Duration.ofSeconds(2), request);
        assertThat(response.getResultsList().subList(0, 3)).extracting(r -> r.getAiTransactionSuggestion().getCategory())
                .containsExactly("SUBSCRIPTION", "SHOPPING", "LEISURE_AND_TRAVEL");
        assertThat(response.getResultsList()).allMatch(r -> r.getMerchantLabelSource() == CategorySource.CATEGORY_SOURCE_MCC);
        assertThat(response.getResults(3).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_GENERAL_RETAILER);
    }

    @Test void shortAlphanumericMerchantNamesRemainAvailableForAi() {
        assertThat(CounterpartyGrpcService.sanitize("3F")).isEqualTo("3f");
        assertThat(CounterpartyGrpcService.sanitize("SHOP 123456")).isEqualTo("shop");
    }

    @Test void missingClaudeConfigurationPreservesMccAndMarksIncomplete() {
        var result = run(new ClaudeMerchantLabelProvider("", ""), Duration.ofSeconds(1),
                item("mcc", "").setMerchantCategoryCode("5411").build(), item("ai", "synthetic shop").build());
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResults(0).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_MCC);
        assertThat(result.getResults(1).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
    }
    @Test void deadlineReservesTimeAndSkipsProvider() throws Exception {
        var scheduler = java.util.concurrent.Executors.newSingleThreadScheduledExecutor();
        var context = Context.current().withDeadline(Deadline.after(100, TimeUnit.MILLISECONDS), scheduler);
        var result = context.call(() -> run((inputs, categories, timeout) -> { throw new AssertionError("must not call"); }, Duration.ofSeconds(3), item("x", "shop").build()));
        assertThat(result.getIncomplete()).isTrue();
        context.cancel(null);
        scheduler.shutdownNow();
    }
    @Test void cancellationInterruptsProviderAndPreservesMcc() throws Exception {
        var context = Context.current().withCancellation();
        var interrupted = new java.util.concurrent.CountDownLatch(1);
        var result = context.call(() -> run((inputs, categories, timeout) -> {
            context.cancel(null);
            try {
                Thread.sleep(1000);
                return List.of(good());
            } catch (InterruptedException exception) {
                interrupted.countDown();
                throw exception;
            }
        }, Duration.ofSeconds(2), item("mcc", "").setMerchantCategoryCode("5411").build(), item("ai", "shop").build()));
        assertThat(interrupted.await(1, TimeUnit.SECONDS)).isTrue();
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResults(0).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER);
        assertThat(result.getResults(1).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
    }

    @Test void absentStatusIsDistinguishableFromComplete() {
        assertThat(CategorizeMerchantsResponse.getDefaultInstance().hasIncomplete()).isFalse();
        var response = run((inputs, categories, timeout) -> List.of(good()), Duration.ofSeconds(1), item("a", "shop").build());
        assertThat(response.hasIncomplete()).isTrue();
        assertThat(response.getIncomplete()).isFalse();
    }

}
