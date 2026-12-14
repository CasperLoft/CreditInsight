package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.analysis.v1.CategorizationStatus;
import com.creditinsight.counterparties.v1.*;
import io.grpc.ManagedChannel;
import io.grpc.ManagedChannelBuilder;
import io.grpc.StatusRuntimeException;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.TimeUnit;
import org.springframework.beans.factory.DisposableBean;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

/** Synchronous categorization boundary. Merchant text is sent only when fallback is enabled by both the server and the caller. */
@Component
final class CounterpartiesClient implements DisposableBean {
    private static final List<String> CATEGORY_NAMES = Arrays.stream(Category.values()).map(Enum::name).toList();
    private final ManagedChannel channel;
    private final CounterpartyServiceGrpc.CounterpartyServiceBlockingStub stub;
    private final boolean aiEnabled;
    private final Duration timeout;
    private final java.util.function.Function<CategorizeMerchantsRequest, CategorizeMerchantsResponse> call;

    @org.springframework.beans.factory.annotation.Autowired
    CounterpartiesClient(@Value("${counterparties.address:localhost:9091}") String address,
            @Value("${counterparties.timeout:PT24S}") Duration timeout,
            @Value("${counterparties.ai-enabled:false}") boolean aiEnabled) {
        if (timeout.isZero() || timeout.isNegative()) throw new IllegalArgumentException("counterparties.timeout must be positive");
        // Aspire supplies an http:// endpoint; standalone configuration may use host:port.
        String target = address.startsWith("http://") ? address.substring("http://".length()) : address;
        if (target.contains("://")) throw new IllegalArgumentException("counterparties.address must use plaintext HTTP");
        this.channel = ManagedChannelBuilder.forTarget(target).usePlaintext().build();
        this.stub = CounterpartyServiceGrpc.newBlockingStub(channel);
        this.timeout = timeout;
        this.aiEnabled = aiEnabled;
        this.call = request -> stub.withDeadlineAfter(timeout.toMillis(), TimeUnit.MILLISECONDS).categorizeMerchants(request);
    }

    CounterpartiesClient(boolean aiEnabled,
            java.util.function.Function<CategorizeMerchantsRequest, CategorizeMerchantsResponse> call) {
        this.channel = null;
        this.stub = null;
        this.timeout = Duration.ofSeconds(24);
        this.aiEnabled = aiEnabled;
        this.call = call;
    }

    record Batch(Map<String, MerchantCategory> categories, CategorizationStatus status, List<ClaudeCallDiagnostic> claudeCalls) {}

    Batch categorize(List<Transaction> transactions, boolean fallbackRequested) {
        boolean useAi = aiEnabled && fallbackRequested;
        var request = CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(useAi);
        if (useAi) request.addAllAllowedTransactionCategories(CATEGORY_NAMES);
        var inputs = new LinkedHashMap<String, Transaction>();
        for (var transaction : transactions) {
            if (inputs.putIfAbsent(transaction.transactionId(), transaction) != null)
                throw new IllegalArgumentException("transaction_id must be unique");
            var descriptor = MerchantDescriptor.newBuilder().setDescriptorId(transaction.transactionId());
            if (transaction.merchantCategoryCode() != null)
                descriptor.setMerchantCategoryCode(transaction.merchantCategoryCode());
            if (useAi) {
                if (transaction.counterparty() != null) descriptor.setText(transaction.counterparty());
                descriptor.setDescription(String.join(" ", transaction.remittanceInformation()));
                descriptor.setDirection(transaction.direction() == TransactionDirection.CREDIT
                        ? PaymentDirection.PAYMENT_DIRECTION_CREDIT : PaymentDirection.PAYMENT_DIRECTION_DEBIT);
            }
            request.addDescriptors(descriptor);
        }
        if (inputs.isEmpty()) return new Batch(Map.of(), CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE, List.of());
        try {
            var response = call.apply(request.build());
            var results = new LinkedHashMap<String, MerchantCategory>();
            for (var result : response.getResultsList()) {
                var original = inputs.get(result.getDescriptorId());
                if (original == null || results.containsKey(result.getDescriptorId())
                        || result.hasMerchantCategoryCode() != (original.merchantCategoryCode() != null)
                        || (result.hasMerchantCategoryCode() && !result.getMerchantCategoryCode().equals(original.merchantCategoryCode())))
                    return unknown(inputs, response.getClaudeCallsList());
                var suggestion = result.getAiTransactionSuggestion();
                boolean validSuggestion = useAi && CATEGORY_NAMES.contains(suggestion.getCategory())
                        && !Category.UNKNOWN.name().equals(suggestion.getCategory())
                        && !suggestion.getExplanation().isBlank() && suggestion.getExplanation().length() <= 500;
                results.put(result.getDescriptorId(), validSuggestion ? result
                        : result.toBuilder().clearAiTransactionSuggestion().build());
            }
            if (results.size() != inputs.size()) return unknown(inputs, response.getClaudeCallsList());
            var status = !response.hasIncomplete() ? CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED
                    : response.getIncomplete() ? CategorizationStatus.CATEGORIZATION_STATUS_INCOMPLETE
                    : CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE;
            return new Batch(Map.copyOf(results), status, response.getClaudeCallsList());
        } catch (StatusRuntimeException exception) {
            return unknown(inputs, List.of());
        }
    }

    private static Batch unknown(Map<String, Transaction> inputs, List<ClaudeCallDiagnostic> calls) {
        var results = new LinkedHashMap<String, MerchantCategory>();
        inputs.forEach((id, tx) -> {
            var result = MerchantCategory.newBuilder().setDescriptorId(id)
                    .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN)
                    .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
            if (tx.merchantCategoryCode() != null) result.setMerchantCategoryCode(tx.merchantCategoryCode());
            results.put(id, result.build());
        });
        return new Batch(Map.copyOf(results), CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED, calls);
    }

    @Override public void destroy() { if (channel != null) channel.shutdown(); }
}
