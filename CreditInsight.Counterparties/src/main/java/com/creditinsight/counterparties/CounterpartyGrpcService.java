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
                                      @Value("${counterparties.ai.timeout:PT20S}") Duration timeout) {
        this.lookup = lookup; this.provider = provider; this.timeout = timeout;
    }
    @Override public void categorizeMerchants(CategorizeMerchantsRequest request, StreamObserver<CategorizeMerchantsResponse> observer) {
        var response = CategorizeMerchantsResponse.newBuilder();
        var results = new ArrayList<MerchantCategory.Builder>();
        var eligible = new LinkedHashMap<MerchantLabelProvider.Input, List<Integer>>();
        var categories = request.getAiFallbackEnabled()
                ? request.getAllowedTransactionCategoriesList().stream().distinct().toList() : List.<String>of();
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
            boolean needsTransactionContext = !categories.isEmpty() && switch (result.getMerchantLabel()) {
                case MERCHANT_LABEL_PASSENGER_TRANSPORT, MERCHANT_LABEL_FITNESS_RECREATION,
                     MERCHANT_LABEL_DIGITAL_MEDIA, MERCHANT_LABEL_TELECOMMUNICATIONS_PROVIDER,
                     MERCHANT_LABEL_MEMBERSHIP_SERVICES -> true;
                default -> false;
            };
            if (request.getAiFallbackEnabled() && validMcc
                    && (result.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN || needsTransactionContext)) {
                var sanitized = sanitize(descriptor.getText());
                String direction = switch (descriptor.getDirection()) {
                    case PAYMENT_DIRECTION_CREDIT -> "credit";
                    case PAYMENT_DIRECTION_DEBIT -> "debit";
                    default -> "";
                };
                if (categories.isEmpty()) direction = "";
                String description = direction.isEmpty() ? "" : sanitizeDescription(descriptor.getDescription());
                String visaCategory = direction.isEmpty() || !result.hasVisaMccMatch()
                        ? "" : result.getVisaMccMatch().getTitle();
                if (sanitized.isEmpty() && description.isEmpty() && visaCategory.isEmpty()) incomplete = true;
                else {
                    var input = new MerchantLabelProvider.Input(sanitized, description, direction, visaCategory);
                    eligible.computeIfAbsent(input, ignored -> new ArrayList<>()).add(results.size());
                }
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
                var batches = new ArrayList<List<MerchantLabelProvider.Input>>();
                var diagnostics = new ArrayList<java.util.concurrent.atomic.AtomicReference<ClaudeCallDiagnostic>>();
                var inputs = List.copyOf(eligible.keySet());
                var providerDeadline = callDeadline;
                Context.CancellationListener cancellation = ignored -> futures.forEach(future -> future.cancel(true));
                try {
                    for (int start = 0; start < inputs.size(); start += AI_BATCH_SIZE) {
                        var batch = List.copyOf(inputs.subList(start, Math.min(start + AI_BATCH_SIZE, inputs.size())));
                        batches.add(batch);
                        var diagnostic = new java.util.concurrent.atomic.AtomicReference<ClaudeCallDiagnostic>();
                        diagnostics.add(diagnostic);
                        futures.add(executor.submit(() -> {
                            long remaining = providerDeadline.timeRemaining(TimeUnit.NANOSECONDS);
                            if (remaining <= 0) throw new TimeoutException("Provider budget expired");
                            return provider.classifyWithDiagnostics(batch, categories, Duration.ofNanos(remaining), diagnostic::set);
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
                            var recorded = diagnostics.get(batchIndex).get();
                            if (recorded != null) {
                                if (recorded.getFailureType().isEmpty()) {
                                    var pending = recorded.toBuilder()
                                            .setFailureType(cause instanceof TimeoutException ? "timeout" : "interrupted");
                                    try {
                                        pending.setDurationMs(Math.max(0, Duration.between(
                                                java.time.Instant.parse(recorded.getStartedAtUtc()), java.time.Instant.now()).toMillis()));
                                    } catch (java.time.DateTimeException ignored) { }
                                    recorded = pending.build();
                                }
                                response.addClaudeCalls(withDecisions(recorded, batch, eligible, results, null, categories));
                            }
                            continue;
                        }
                        var recorded = diagnostics.get(batchIndex).get();
                        if (recorded != null) response.addClaudeCalls(withDecisions(recorded, batch, eligible, results, suggestions, categories));
                        if (suggestions == null || suggestions.size() != batch.size()) { incomplete = true; continue; }
                        for (int i = 0; i < batch.size(); i++) {
                            var suggestion = suggestions.get(i);
                            var input = batch.get(i);
                            var label = acceptedMerchantLabel(input, suggestion);
                            var category = acceptedTransactionCategory(input, suggestion, categories);
                            for (var index : eligible.get(input)) {
                                var result = results.get(index);
                                if (label == null && result.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                                    incomplete = true;
                                if (label != null && result.getMerchantLabel() == MerchantLabel.MERCHANT_LABEL_UNKNOWN) {
                                    result.setMerchantLabel(label).setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_AI)
                                            .setExplanation(suggestion.explanation().strip());
                                }
                                if (category != null) result.setAiTransactionSuggestion(category);
                            }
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
    private static ClaudeCallDiagnostic withDecisions(ClaudeCallDiagnostic call, List<MerchantLabelProvider.Input> batch,
            Map<MerchantLabelProvider.Input, List<Integer>> eligible, List<MerchantCategory.Builder> results,
            List<MerchantLabelProvider.Suggestion> suggestions, List<String> categories) {
        var out = call.toBuilder();
        for (int i = 0; i < batch.size(); i++) {
            var input = batch.get(i);
            var entry = ClaudeInputDecision.newBuilder().setInputId(i);
            for (int index : eligible.get(input)) entry.addTransactionIds(results.get(index).getDescriptorId());
            if (suggestions == null || i >= suggestions.size() || suggestions.get(i) == null) {
                entry.setMerchantDecision("unavailable").setCategoryDecision("unavailable");
            } else {
                var suggestion = suggestions.get(i);
                entry.setMerchantDecision(merchantDecision(input, suggestion));
                entry.setCategoryDecision(categoryDecision(input, suggestion, categories));
            }
            out.addInputs(entry);
        }
        return out.build();
    }

    private static String merchantDecision(MerchantLabelProvider.Input input, MerchantLabelProvider.Suggestion suggestion) {
        if (input.merchant().isEmpty()) return "rejected_missing_merchant";
        if (!"high".equals(suggestion.confidence())) return "rejected_low_confidence";
        if (suggestion.explanation() == null || suggestion.explanation().isBlank() || suggestion.explanation().length() > 500)
            return "rejected_invalid_explanation";
        return acceptedMerchantLabel(input, suggestion) == null ? "rejected_unknown_or_invalid_label" : "accepted";
    }

    private static String categoryDecision(MerchantLabelProvider.Input input, MerchantLabelProvider.Suggestion suggestion, List<String> categories) {
        if (input.direction().isEmpty()) return "rejected_missing_direction";
        if (suggestion.category() == null || "UNKNOWN".equals(suggestion.category()) || !categories.contains(suggestion.category()))
            return "rejected_unknown_or_invalid_category";
        if (!"high".equals(suggestion.categoryConfidence())) return "rejected_low_confidence";
        if (suggestion.categoryExplanation() == null || suggestion.categoryExplanation().isBlank() || suggestion.categoryExplanation().length() > 500)
            return "rejected_invalid_explanation";
        return "accepted";
    }

    private static MerchantLabel acceptedMerchantLabel(MerchantLabelProvider.Input input,
                                                        MerchantLabelProvider.Suggestion suggestion) {
        if (input.merchant().isEmpty() || suggestion == null || !highConfidence(suggestion.confidence(), suggestion.explanation()))
            return null;
        try {
            var label = MerchantLabel.valueOf(suggestion.label());
            return switch (label) {
                case UNRECOGNIZED, MERCHANT_LABEL_UNSPECIFIED, MERCHANT_LABEL_UNKNOWN -> null;
                default -> label;
            };
        } catch (IllegalArgumentException | NullPointerException ignored) {
            return null;
        }
    }

    private static AiTransactionSuggestion acceptedTransactionCategory(MerchantLabelProvider.Input input,
                MerchantLabelProvider.Suggestion suggestion, List<String> allowedCategories) {
        if (input.direction().isEmpty() || suggestion == null || suggestion.category() == null
                || "UNKNOWN".equals(suggestion.category()) || !allowedCategories.contains(suggestion.category())
                || !highConfidence(suggestion.categoryConfidence(), suggestion.categoryExplanation()))
            return null;
        return AiTransactionSuggestion.newBuilder().setCategory(suggestion.category())
                .setExplanation(suggestion.categoryExplanation().strip()).build();
    }

    private static boolean highConfidence(String confidence, String explanation) {
        return "high".equals(confidence) && explanation != null && !explanation.isBlank() && explanation.length() <= 500;
    }

    // These filters are not a personal-data detector.
    private static boolean rejectsText(String text) {
        return text == null || text.length() > 256 || text.matches("(?is).*(https?://|www\\.|@).*");
    }

    static String sanitizeDescription(String description) {
        if (rejectsText(description)) return "";
        return Arrays.stream(description.replaceAll("[^\\p{L}\\p{M}\\p{N}]+", " ").strip().split(" "))
                .filter(token -> token.codePoints().anyMatch(Character::isLetter))
                .collect(java.util.stream.Collectors.joining(" ")).toLowerCase(Locale.ROOT);
    }

    static String sanitize(String text) {
        if (rejectsText(text)) return "";
        var out = new StringBuilder();
        for (var token : text.split("\\s+")) {
            if (token.matches(".*\\d.*") && !token.matches("(?iu)\\p{L}{0,3}\\d{1,2}\\p{L}{1,3}")) continue;
            var cleaned = token.replaceAll("[^\\p{L}\\p{M}\\p{N}]", "");
            if (!cleaned.isEmpty()) { if (!out.isEmpty()) out.append(' '); out.append(cleaned); }
        }
        return out.toString().strip().toLowerCase(Locale.ROOT);
    }
}
