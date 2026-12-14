package com.creditinsight.counterparties;

import java.time.Duration;
import java.util.List;

/** Provider boundary: only sanitized text, payment direction and verified Visa category titles cross it. */
interface MerchantLabelProvider {
    record Input(String merchant, String description, String direction, String visaCategory) {}

    record Suggestion(String label, String confidence, String explanation,
                      String category, String categoryConfidence, String categoryExplanation) {
        Suggestion(String label, String confidence, String explanation) {
            this(label, confidence, explanation, "", "", "");
        }
    }

    default List<Suggestion> classifyWithDiagnostics(List<Input> inputs, List<String> categories, Duration timeout,
            java.util.function.Consumer<com.creditinsight.counterparties.v1.ClaudeCallDiagnostic> observer) throws Exception {
        return classify(inputs, categories, timeout);
    }

    List<Suggestion> classify(List<Input> inputs, List<String> categories, Duration timeout) throws Exception;
}
