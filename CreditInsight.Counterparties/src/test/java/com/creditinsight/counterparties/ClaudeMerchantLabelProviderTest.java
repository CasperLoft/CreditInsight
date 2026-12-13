package com.creditinsight.counterparties;

import static org.assertj.core.api.Assertions.*;

import com.fasterxml.jackson.databind.ObjectMapper;
import java.util.List;
import java.util.Map;
import org.junit.jupiter.api.Test;

class ClaudeMerchantLabelProviderTest {
    private final ClaudeMerchantLabelProvider provider = new ClaudeMerchantLabelProvider("", "");
    private final ObjectMapper json = new ObjectMapper();

    private String response(List<Map<String, String>> entries) throws Exception {
        var output = json.writeValueAsString(Map.of("results", entries));
        return json.writeValueAsString(Map.of("stop_reason", "end_turn", "content",
                List.of(Map.of("type", "text", "text", output))));
    }

    private Map<String, String> entry(String merchant, String label) {
        return Map.of("merchant", merchant, "label", label, "confidence", "high", "explanation", "reason");
    }

    @Test void refusesNonFinalOrMissingContent() {
        for (var body : new String[]{"{\"stop_reason\":\"refusal\",\"content\":[]}", "{\"stop_reason\":\"max_tokens\",\"content\":[]}", "{\"stop_reason\":\"end_turn\",\"content\":[]}"})
            assertThatThrownBy(() -> provider.parseResponse(body, List.of("shop"))).isInstanceOf(IllegalArgumentException.class);
    }

    @Test void matchesReorderedResultsByMerchantText() throws Exception {
        var body = response(List.of(entry("cafe", "MERCHANT_LABEL_FOOD_SERVICE"),
                entry("shop", "MERCHANT_LABEL_GROCERY_RETAILER")));
        var result = provider.parseResponse(body, List.of("shop", "cafe"));
        assertThat(result).extracting(MerchantLabelProvider.Suggestion::label)
                .containsExactly("MERCHANT_LABEL_GROCERY_RETAILER", "MERCHANT_LABEL_FOOD_SERVICE");
    }

    @Test void acceptsThinkingBeforeTheSingleStructuredTextBlock() throws Exception {
        var output = json.writeValueAsString(Map.of("results", List.of(entry("shop", "MERCHANT_LABEL_GROCERY_RETAILER"))));
        var body = json.writeValueAsString(Map.of("stop_reason", "end_turn", "content", List.of(
                Map.of("type", "thinking", "thinking", "ignored"),
                Map.of("type", "redacted_thinking", "data", "ignored"),
                Map.of("type", "text", "text", output))));
        assertThat(provider.parseResponse(body, List.of("shop"))).extracting(ClaudeMerchantLabelProvider.Suggestion::label)
                .containsExactly("MERCHANT_LABEL_GROCERY_RETAILER");
        var ambiguous = json.writeValueAsString(Map.of("stop_reason", "end_turn", "content", List.of(
                Map.of("type", "text", "text", output), Map.of("type", "text", "text", output))));
        assertThatThrownBy(() -> provider.parseResponse(ambiguous, List.of("shop"))).isInstanceOf(IllegalArgumentException.class);
    }

    @Test void rejectsMissingDuplicateOrUnexpectedMerchants() throws Exception {
        var shop = entry("shop", "MERCHANT_LABEL_GROCERY_RETAILER");
        var other = entry("other", "MERCHANT_LABEL_FOOD_SERVICE");
        for (var entries : List.of(List.of(shop), List.of(shop, shop), List.of(shop, other))) {
            var body = response(entries);
            assertThatThrownBy(() -> provider.parseResponse(body, List.of("shop", "cafe")))
                    .isInstanceOf(IllegalArgumentException.class);
        }
        var malformed = "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"{\\\"results\\\":[{\\\"label\\\":\\\"bad\\\"}]}\"}]}";
        assertThatThrownBy(() -> provider.parseResponse(malformed, List.of("shop"))).isInstanceOf(IllegalArgumentException.class);
    }
}
