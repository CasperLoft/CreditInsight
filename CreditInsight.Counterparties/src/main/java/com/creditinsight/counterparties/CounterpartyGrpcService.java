package com.creditinsight.counterparties;

import com.creditinsight.counterparties.v1.*;
import io.grpc.Context;
import io.grpc.Deadline;
import io.grpc.stub.StreamObserver;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.*;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Service;
import org.slf4j.LoggerFactory;

@Service
class CounterpartyGrpcService extends CounterpartyServiceGrpc.CounterpartyServiceImplBase {
    private static final org.slf4j.Logger log = LoggerFactory.getLogger(CounterpartyGrpcService.class);
    private static final int AI_BATCH_SIZE = 8;
    private static final int AI_MAX_CONCURRENT_BATCHES = 4;
    private final MccCategoryLookup lookup;
    private final MerchantLabelProvider provider;
    private final Duration timeout;
    CounterpartyGrpcService(MccCategoryLookup lookup, MerchantLabelProvider provider,
                                      @Value("${counterparties.ai.timeout:PT10S}") Duration timeout) {
        this.lookup = lookup; this.provider = provider; this.timeout = timeout;
    }
    @Override public void categorizeMerchants(CategorizeMerchantsRequest request, StreamObserver<CategorizeMerchantsResponse> observer) {
        var response = CategorizeMerchantsResponse.newBuilder();
        var results = new ArrayList<MerchantCategory.Builder>();
        var eligible = new LinkedHashMap<String, List<Integer>>();
        boolean incomplete = false;
        for (var descriptor : request.getDescriptorsList()) {
            var result = MerchantCategory.newBuilder().setDescriptorId(descriptor.getDescriptorId())
                    .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN).setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
            if (descriptor.hasMerchantCategoryCode()) {
                var originalCode = descriptor.getMerchantCategoryCode();
                result.setMerchantCategoryCode(originalCode);
                lookup.find(originalCode).ifPresent(match -> {
                    result.setSource(CategorySource.CATEGORY_SOURCE_MCC).setVisaMccMatch(match.visaMatch()).setMerchantLabel(match.merchantLabel());
                    if (match.merchantLabel() != MerchantLabel.MERCHANT_LABEL_UNKNOWN) result.setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_MCC);
                });
            }
            boolean validMcc = !descriptor.hasMerchantCategoryCode()
                    || descriptor.getMerchantCategoryCode().matches("[0-9]{4}");
            if (request.getAiFallbackEnabled() && validMcc && result.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN) {
                var sanitized = sanitize(descriptor.getText());
                if (sanitized.isEmpty()) incomplete = true;
                else eligible.computeIfAbsent(sanitized, ignored -> new ArrayList<>()).add(results.size());
            }
            results.add(result);
        }
        if (!eligible.isEmpty()) {
            log.info("AI fallback requested for {} unique sanitized descriptors", eligible.size());
            var context = Context.current();
            // Recompute the remaining budget after scheduling, reserving time to reply.
            long configuredNanos;
            try { configuredNanos = timeout.toNanos(); }
            catch (ArithmeticException exception) { configuredNanos = timeout.isNegative() ? Long.MIN_VALUE : Long.MAX_VALUE; }
            var callDeadline = Deadline.after(configuredNanos, TimeUnit.NANOSECONDS);
            if (context.getDeadline() != null) {
                callDeadline = callDeadline.minimum(context.getDeadline().offset(-200, TimeUnit.MILLISECONDS));
            }
            if (callDeadline.isExpired() || context.isCancelled()) incomplete = true;
            else {
                var executor = Executors.newFixedThreadPool(AI_MAX_CONCURRENT_BATCHES, Thread.ofVirtual().factory());
                var futures = new ArrayList<Future<List<MerchantLabelProvider.Suggestion>>>();
                var batches = new ArrayList<List<String>>();
                var names = List.copyOf(eligible.keySet());
                var providerDeadline = callDeadline;
                Context.CancellationListener cancellation = ignored -> futures.forEach(future -> future.cancel(true));
                try {
                    for (int start = 0; start < names.size(); start += AI_BATCH_SIZE) {
                        var batch = List.copyOf(names.subList(start, Math.min(start + AI_BATCH_SIZE, names.size())));
                        batches.add(batch);
                        futures.add(executor.submit(() -> {
                            long remaining = providerDeadline.timeRemaining(TimeUnit.NANOSECONDS);
                            if (remaining <= 0) throw new TimeoutException("Provider budget expired");
                            return provider.classify(batch, Duration.ofNanos(remaining));
                        }));
                    }
                    context.addListener(cancellation, Runnable::run);
                    for (int batchIndex = 0; batchIndex < batches.size(); batchIndex++) {
                        var batch = batches.get(batchIndex);
                        List<MerchantLabelProvider.Suggestion> suggestions;
                        try {
                            long remaining = callDeadline.timeRemaining(TimeUnit.NANOSECONDS);
                            var future = futures.get(batchIndex);
                            // A later batch may already have completed even if the deadline has just expired.
                            if (remaining <= 0 && !future.isDone()) throw new TimeoutException("Provider budget expired");
                            suggestions = future.get(Math.max(0, remaining), TimeUnit.NANOSECONDS);
                        } catch (Exception exception) {
                            if (exception instanceof InterruptedException) Thread.currentThread().interrupt();
                            Throwable cause = exception instanceof ExecutionException && exception.getCause() != null
                                    ? exception.getCause() : exception;
                            // Messages and stack traces can contain provider or merchant data.
                            log.warn("AI merchant fallback batch failed (type: {})", cause.getClass().getSimpleName());
                            incomplete = true;
                            continue;
                        }
                        if (suggestions == null || suggestions.size() != batch.size()) { incomplete = true; continue; }
                        for (int i = 0; i < batch.size(); i++) {
                            var suggestion = suggestions.get(i);
                            MerchantLabel label = null;
                            try { if (suggestion != null) label = MerchantLabel.valueOf(suggestion.label()); }
                            catch (IllegalArgumentException | NullPointerException ignored) { }
                            if (label == null || label == MerchantLabel.UNRECOGNIZED || label == MerchantLabel.MERCHANT_LABEL_UNSPECIFIED
                                    || label == MerchantLabel.MERCHANT_LABEL_UNKNOWN || !"high".equals(suggestion.confidence())
                                    || suggestion.explanation() == null || suggestion.explanation().isBlank() || suggestion.explanation().length() > 500) {
                                incomplete = true; continue;
                            }
                            for (var index : eligible.get(batch.get(i))) results.get(index).setMerchantLabel(label)
                                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_AI).setExplanation(suggestion.explanation().strip());
                        }
                    }
                } finally {
                    context.removeListener(cancellation);
                    futures.forEach(future -> future.cancel(true));
                    executor.shutdownNow();
                }
            }
        }
        for (var result : results) response.addResults(result);
        observer.onNext(response.setIncomplete(incomplete).build()); observer.onCompleted();
    }
    // This filter is not a personal-data detector.
    static String sanitize(String text) {
        if (text == null || text.length() > 256 || text.matches("(?is).*(https?://|www\\.|@).*")) return "";
        var out = new StringBuilder();
        for (var token : text.split("\\s+")) {
            if (token.matches(".*\\d.*")) continue;
            var cleaned = token.replaceAll("[^\\p{L}\\p{M}]", "");
            if (!cleaned.isEmpty()) { if (!out.isEmpty()) out.append(' '); out.append(cleaned); }
        }
        return out.toString().strip().toLowerCase(Locale.ROOT);
    }
}
