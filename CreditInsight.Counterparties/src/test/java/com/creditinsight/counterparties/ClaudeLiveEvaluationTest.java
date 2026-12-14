package com.creditinsight.counterparties;

import com.creditinsight.counterparties.v1.*;
import com.fasterxml.jackson.databind.ObjectMapper;
import io.grpc.stub.StreamObserver;
import java.nio.file.Files;
import java.nio.file.Path;
import java.time.Duration;
import java.time.Instant;
import java.util.ArrayList;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.atomic.AtomicReference;
import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.condition.EnabledIfEnvironmentVariable;
import static org.assertj.core.api.Assertions.assertThat;

/** An explicit, billable synthetic-data evaluation; normal builds never call Claude. */
@EnabledIfEnvironmentVariable(named = "CREDITINSIGHT_CLAUDE_LIVE_EVAL", matches = "true")
class ClaudeLiveEvaluationTest {
    private record Case(String id, String text, String mcc, String expected) { }
    private record Dataset(String version, List<Case> cases) { }

    @Test void evaluateSyntheticMerchantsThroughCategorizer() throws Exception {
        String key = System.getenv("ANTHROPIC_API_KEY");
        String model = System.getenv("COUNTERPARTIES_AI_MODEL");
        assertThat(key).as("ANTHROPIC_API_KEY must be configured").isNotBlank();
        assertThat(model).as("COUNTERPARTIES_AI_MODEL must be configured").isNotBlank();
        var json = new ObjectMapper();
        var dataset = json.readValue(getClass().getResourceAsStream("/claude-evaluation-v1.json"), Dataset.class);
        var usages = java.util.Collections.synchronizedList(new ArrayList<ClaudeMerchantLabelProvider.Usage>());
        var provider = new ClaudeMerchantLabelProvider(key, model, usages::add);
        var errors = java.util.Collections.synchronizedList(new ArrayList<String>());
        MerchantLabelProvider observed = (inputs, categories, timeout) -> {
            try { return provider.classify(inputs, categories, timeout); }
            catch (Exception e) {
                // Never persist provider response bodies, headers, keys or exception messages.
                errors.add(e.getClass().getSimpleName());
                throw e;
            }
        };
        var request = CategorizeMerchantsRequest.newBuilder().setAiFallbackEnabled(true);
        for (var c : dataset.cases()) {
            var descriptor = MerchantDescriptor.newBuilder().setDescriptorId(c.id()).setText(c.text());
            if (c.mcc() != null) descriptor.setMerchantCategoryCode(c.mcc());
            request.addDescriptors(descriptor);
        }
        var runs = new ArrayList<Map<String, Object>>();
        for (String phase : List.of("cold", "subsequent")) {
            var ref = new AtomicReference<CategorizeMerchantsResponse>();
            long start = System.nanoTime();
            new CounterpartyGrpcService(new MccCategoryLookup(), observed, Duration.ofSeconds(60))
                    .categorizeMerchants(request.build(), new StreamObserver<>() {
                        public void onNext(CategorizeMerchantsResponse response) { ref.set(response); }
                        public void onError(Throwable error) { throw new AssertionError(error); }
                        public void onCompleted() { }
                    });
            var response = ref.get();
            var cases = new ArrayList<Map<String, Object>>();
            for (int i = 0; i < dataset.cases().size(); i++) {
                var c = dataset.cases().get(i);
                var result = response.getResults(i);
                cases.add(Map.of("id", c.id(), "expected", c.expected(), "actual", result.getMerchantLabel().name(),
                        "source", result.getMerchantLabelSource().name(), "matches", c.expected().equals(result.getMerchantLabel().name())));
            }
            var run = new LinkedHashMap<String, Object>();
            run.put("phase", phase);
            run.put("latencyMs", (System.nanoTime() - start) / 1_000_000);
            run.put("incomplete", response.getIncomplete());
            run.put("cases", cases);
            runs.add(run);
        }
        var report = new LinkedHashMap<String, Object>();
        report.put("timestampUtc", Instant.now().toString());
        report.put("datasetVersion", dataset.version());
        report.put("promptVersion", ClaudeMerchantLabelProvider.PROMPT_VERSION);
        report.put("model", model);
        report.put("runs", runs);
        report.put("providerUsage", usages);
        report.put("errors", errors);
        var path = Path.of("target", "claude-evaluation.json");
        Files.createDirectories(path.getParent());
        json.writerWithDefaultPrettyPrinter().writeValue(path.toFile(), report);
        assertThat(errors).as("Live Claude requests failed; see target/claude-evaluation.json").isEmpty();
        assertThat(usages).as("Two live requests must reach Claude").hasSize(2);
        for (var run : runs) {
            @SuppressWarnings("unchecked") var cases = (List<Map<String, Object>>) run.get("cases");
            assertThat(cases).anyMatch(c -> c.get("source").equals("CATEGORY_SOURCE_AI"));
            assertThat(cases.get(0).get("actual")).isEqualTo(cases.get(1).get("actual"));
            assertThat(cases.get(5).get("actual")).isEqualTo("MERCHANT_LABEL_UNKNOWN");
            assertThat(cases.get(6).get("source")).isEqualTo("CATEGORY_SOURCE_MCC");
        }
    }
}
