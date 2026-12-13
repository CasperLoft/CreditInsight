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
        var result = new AtomicReference<CategorizeMerchantsResponse>();
        new CounterpartyGrpcService(new MccCategoryLookup(), provider, timeout).categorizeMerchants(
                CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(enabled).addAllDescriptors(List.of(items)).build(), new StreamObserver<>() {
                    public void onNext(CategorizeMerchantsResponse value) { result.set(value); }
                    public void onError(Throwable error) { throw new AssertionError(error); }
                    public void onCompleted() { }
                });
        return result.get();
    }
    @Test void disabledFallbackDoesNotCallProviderOrMarkUnknownItemsIncomplete() {
        var result = run(false, (names, timeout) -> { throw new AssertionError("must not call"); }, Duration.ofSeconds(1),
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
        var result = run((names, timeout) -> { seen.set(names); return List.of(good(), good()); }, Duration.ofSeconds(1),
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
        var result = run((names, timeout) -> { throw new AssertionError("must not call"); }, Duration.ofSeconds(1),
                item("email", "person@example.com").setMerchantCategoryCode("6012").build(), item("url", "https://example.com").build(),
                item("digits", "12345").build(), item("long", "a".repeat(257)).build());
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResultsList()).allMatch(r -> r.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN);
    }
    @Test void invalidMissingAndUncertainResponsesStayUnknown() {
        var bad = Arrays.asList(new MerchantLabelProvider.Suggestion("MADE_UP", "high", "x"),
                new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_FOOD_SERVICE", "low", "x"),
                new MerchantLabelProvider.Suggestion("MERCHANT_LABEL_FOOD_SERVICE", "high", ""), null);
        var result = run((names, timeout) -> bad, Duration.ofSeconds(1), item("1", "one").build(), item("2", "two").build(), item("3", "three").build(), item("4", "four").build());
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResultsList()).allMatch(r -> r.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN);
        var missing = run((names, timeout) -> List.of(), Duration.ofSeconds(1), item("1", "one").build());
        assertThat(missing.getIncomplete()).isTrue();
    }
    @Test void providerFailureAndTimeoutPreserveMcc() {
        for (MerchantLabelProvider provider : List.<MerchantLabelProvider>of((names, timeout) -> { throw new IllegalStateException("unavailable"); },
                (names, timeout) -> { Thread.sleep(1000); return List.of(good()); })) {
            var result = run(provider, Duration.ofMillis(20), item("mcc", "").setMerchantCategoryCode("5411").build(), item("ai", "shop").setMerchantCategoryCode("6012").build());
            assertThat(result.getIncomplete()).isTrue();
            assertThat(result.getResults(0).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_GROCERY_RETAILER);
            assertThat(result.getResults(1).getMerchantLabel()).isEqualTo(MerchantLabel.MERCHANT_LABEL_UNKNOWN);
            assertThat(result.getResults(1).getVisaMccMatch().getCode()).isEqualTo("6012");
        }
    }
    @Test void largeRequestsAreSplitAndAFailedBatchDoesNotDiscardOtherResults() {
        var items = new ArrayList<MerchantDescriptor>();
        for (char c = 'a'; c <= 'q'; c++) items.add(item(String.valueOf(c), "merchant " + c).build());
        var result = run((names, timeout) -> {
            assertThat(names.size()).isLessThanOrEqualTo(8);
            if (names.contains("merchant i")) throw new IllegalStateException("synthetic failure");
            return names.stream().map(ignored -> good()).toList();
        }, Duration.ofSeconds(2), items.toArray(MerchantDescriptor[]::new));
        assertThat(result.getIncomplete()).isTrue();
        assertThat(result.getResultsList().subList(0, 8)).allMatch(r -> r.getMerchantLabelSource() == CategorySource.CATEGORY_SOURCE_AI);
        assertThat(result.getResultsList().subList(8, 16)).allMatch(r -> r.getMerchantLabelSource() == CategorySource.CATEGORY_SOURCE_UNKNOWN);
        assertThat(result.getResults(16).getMerchantLabelSource()).isEqualTo(CategorySource.CATEGORY_SOURCE_AI);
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
        var result = context.call(() -> run((names, timeout) -> { throw new AssertionError("must not call"); }, Duration.ofSeconds(3), item("x", "shop").build()));
        assertThat(result.getIncomplete()).isTrue();
        context.cancel(null);
        scheduler.shutdownNow();
    }
    @Test void cancellationInterruptsProviderAndPreservesMcc() throws Exception {
        var context = Context.current().withCancellation();
        var interrupted = new java.util.concurrent.CountDownLatch(1);
        var result = context.call(() -> run((names, timeout) -> {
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
        var response = run((names, timeout) -> List.of(good()), Duration.ofSeconds(1), item("a", "shop").build());
        assertThat(response.hasIncomplete()).isTrue();
        assertThat(response.getIncomplete()).isFalse();
    }

}
