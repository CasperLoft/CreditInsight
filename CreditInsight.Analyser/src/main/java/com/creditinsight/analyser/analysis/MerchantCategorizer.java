package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analysis.v1.CategorizationStatus;
import com.creditinsight.categorization.v1.*;
import io.grpc.ManagedChannel;
import io.grpc.ManagedChannelBuilder;
import io.grpc.StatusRuntimeException;
import java.time.Duration;
import java.util.*;
import java.util.concurrent.TimeUnit;
import org.springframework.beans.factory.DisposableBean;
import org.springframework.beans.factory.annotation.Value;
import org.springframework.stereotype.Component;

/** Synchronous categorization boundary. Bank transaction text is never sent unless explicitly enabled for synthetic data. */
@Component
final class MerchantCategorizer implements DisposableBean {
    private final ManagedChannel channel;
    private final MerchantCategorizationServiceGrpc.MerchantCategorizationServiceBlockingStub stub;
    private final boolean syntheticAiEnabled;
    private final Duration timeout;
    private final java.util.function.Function<CategorizeMerchantsRequest, CategorizeMerchantsResponse> call;

    @org.springframework.beans.factory.annotation.Autowired
    MerchantCategorizer(@Value("${categorizer.address:localhost:9091}") String address,
            @Value("${categorizer.timeout:PT12S}") Duration timeout,
            @Value("${categorizer.synthetic-ai-enabled:false}") boolean syntheticAiEnabled) {
        if (timeout.isZero() || timeout.isNegative()) throw new IllegalArgumentException("categorizer.timeout must be positive");
        // Aspire supplies an http:// endpoint; standalone configuration may use host:port.
        String target = address.startsWith("http://") ? address.substring("http://".length()) : address;
        if (target.contains("://")) throw new IllegalArgumentException("categorizer.address must use plaintext HTTP");
        this.channel = ManagedChannelBuilder.forTarget(target).usePlaintext().build();
        this.stub = MerchantCategorizationServiceGrpc.newBlockingStub(channel);
        this.timeout = timeout;
        this.syntheticAiEnabled = syntheticAiEnabled;
        this.call = request -> stub.withDeadlineAfter(timeout.toMillis(), TimeUnit.MILLISECONDS).categorizeMerchants(request);
    }

    MerchantCategorizer(boolean syntheticAiEnabled,
            java.util.function.Function<CategorizeMerchantsRequest, CategorizeMerchantsResponse> call) {
        this.channel = null;
        this.stub = null;
        this.timeout = Duration.ofSeconds(12);
        this.syntheticAiEnabled = syntheticAiEnabled;
        this.call = call;
    }

    record Batch(Map<String, MerchantCategory> categories, CategorizationStatus status) {}

    Batch categorize(List<Transaction> transactions, boolean syntheticData) {
        var descriptors = new ArrayList<MerchantDescriptor>();
        var inputs = new LinkedHashMap<String, Transaction>();
        for (var transaction : transactions) {
            if (inputs.putIfAbsent(transaction.transactionId(), transaction) != null)
                throw new IllegalArgumentException("transaction_id must be unique");
            var descriptor = MerchantDescriptor.newBuilder().setDescriptorId(transaction.transactionId());
            if (transaction.merchantCategoryCode() != null)
                descriptor.setMerchantCategoryCode(transaction.merchantCategoryCode());
            if (syntheticAiEnabled && syntheticData && transaction.counterparty() != null)
                descriptor.setText(transaction.counterparty());
            descriptors.add(descriptor.build());
        }
        if (inputs.isEmpty()) return new Batch(Map.of(), CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE);
        try {
            var response = call.apply(CategorizeMerchantsRequest.newBuilder().addAllDescriptors(descriptors).build());
            var results = new LinkedHashMap<String, MerchantCategory>();
            for (var result : response.getResultsList()) {
                var original = inputs.get(result.getDescriptorId());
                if (original == null || results.putIfAbsent(result.getDescriptorId(), result) != null
                        || result.hasMerchantCategoryCode() != (original.merchantCategoryCode() != null)
                        || (result.hasMerchantCategoryCode() && !result.getMerchantCategoryCode().equals(original.merchantCategoryCode())))
                    return unknown(inputs);
            }
            if (results.size() != inputs.size()) return unknown(inputs);
            var status = !response.hasIncomplete() ? CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED
                    : response.getIncomplete() ? CategorizationStatus.CATEGORIZATION_STATUS_INCOMPLETE
                    : CategorizationStatus.CATEGORIZATION_STATUS_COMPLETE;
            return new Batch(Map.copyOf(results), status);
        } catch (StatusRuntimeException exception) {
            return unknown(inputs);
        }
    }

    private static Batch unknown(Map<String, Transaction> inputs) {
        var results = new LinkedHashMap<String, MerchantCategory>();
        inputs.forEach((id, tx) -> {
            var result = MerchantCategory.newBuilder().setDescriptorId(id)
                    .setSource(CategorySource.CATEGORY_SOURCE_UNKNOWN)
                    .setMerchantLabel(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                    .setMerchantLabelSource(CategorySource.CATEGORY_SOURCE_UNKNOWN);
            if (tx.merchantCategoryCode() != null) result.setMerchantCategoryCode(tx.merchantCategoryCode());
            results.put(id, result.build());
        });
        return new Batch(Map.copyOf(results), CategorizationStatus.CATEGORIZATION_STATUS_UNSPECIFIED);
    }

    @Override public void destroy() { if (channel != null) channel.shutdown(); }
}
