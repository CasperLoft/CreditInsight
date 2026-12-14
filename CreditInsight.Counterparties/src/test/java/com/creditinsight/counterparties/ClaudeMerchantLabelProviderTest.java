package com.creditinsight.counterparties;

import static org.assertj.core.api.Assertions.*;

import com.fasterxml.jackson.databind.ObjectMapper;
import java.util.List;
import java.util.Map;
import org.junit.jupiter.api.Test;

class ClaudeMerchantLabelProviderTest {
    private final ClaudeMerchantLabelProvider provider = new ClaudeMerchantLabelProvider("", "");
    private final ObjectMapper json = new ObjectMapper();

    private String response(List<Map<String, Object>> entries) throws Exception {
        var output = json.writeValueAsString(Map.of("results", entries));
        return json.writeValueAsString(Map.of("stop_reason", "end_turn", "content",
                List.of(Map.of("type", "text", "text", output))));
    }

    private Map<String, Object> entry(int id, String label) {
        return Map.of("id", id, "label", label, "confidence", "high", "explanation", "reason");
    }

    @Test void capturesHttpExchangeWithoutHeadersAndReportsFailures() throws Exception {
        var http = org.mockito.Mockito.mock(java.net.http.HttpClient.class);
        @SuppressWarnings("unchecked")
        java.net.http.HttpResponse<String> reply = org.mockito.Mockito.mock(java.net.http.HttpResponse.class);
        var captured = new java.util.concurrent.atomic.AtomicReference<com.creditinsight.counterparties.v1.ClaudeCallDiagnostic>();
        var classifier = new ClaudeMerchantLabelProvider("secret-key", "test-model", ignored -> {}, http);
        var input = List.of(new MerchantLabelProvider.Input("synthetic shop", "", "debit", ""));
        org.mockito.Mockito.when(http.send(org.mockito.ArgumentMatchers.any(), org.mockito.ArgumentMatchers.<java.net.http.HttpResponse.BodyHandler<String>>any())).thenReturn(reply);
        org.mockito.Mockito.when(reply.statusCode()).thenReturn(200);
        var responseBody = response(List.of(entry(0, "MERCHANT_LABEL_GROCERY_RETAILER")));
        org.mockito.Mockito.when(reply.body()).thenReturn(responseBody);
        classifier.classifyWithDiagnostics(input, List.of("UNKNOWN"), java.time.Duration.ofSeconds(1), captured::set);
        assertThat(captured.get().getRequestBody()).contains("synthetic shop", "test-model").doesNotContain("secret-key");
        assertThat(captured.get().getResponseBody()).isEqualTo(responseBody);
        assertThat(captured.get().getHttpStatus()).isEqualTo(200);
        assertThat(captured.get().hasInputTokens()).isFalse();
        org.mockito.Mockito.when(reply.statusCode()).thenReturn(429);
        assertThatThrownBy(() -> classifier.classifyWithDiagnostics(input, List.of("UNKNOWN"), java.time.Duration.ofSeconds(1), captured::set)).isInstanceOf(IllegalStateException.class);
        assertThat(captured.get().getFailureType()).isEqualTo("provider_error");
        org.mockito.Mockito.when(reply.statusCode()).thenReturn(200);
        org.mockito.Mockito.when(reply.body()).thenReturn("bad json");
        assertThatThrownBy(() -> classifier.classifyWithDiagnostics(input, List.of("UNKNOWN"), java.time.Duration.ofSeconds(1), captured::set)).isInstanceOf(Exception.class);
        assertThat(captured.get().getFailureType()).isEqualTo("invalid_response");
        assertThat(captured.get().getResponseBody()).isEqualTo("bad json");
        org.mockito.Mockito.when(reply.body()).thenReturn("null");
        assertThatThrownBy(() -> classifier.classifyWithDiagnostics(input, List.of("UNKNOWN"), java.time.Duration.ofSeconds(1), captured::set)).isInstanceOf(Exception.class);
        assertThat(captured.get().getFailureType()).isEqualTo("invalid_response");
        org.mockito.Mockito.when(http.send(org.mockito.ArgumentMatchers.any(), org.mockito.ArgumentMatchers.<java.net.http.HttpResponse.BodyHandler<String>>any()))
                .thenThrow(new java.net.http.HttpTimeoutException("timed out"));
        assertThatThrownBy(() -> classifier.classifyWithDiagnostics(input, List.of("UNKNOWN"), java.time.Duration.ofSeconds(1), captured::set)).isInstanceOf(java.net.http.HttpTimeoutException.class);
        assertThat(captured.get().getFailureType()).isEqualTo("timeout");
        assertThat(captured.get().getRequestBody()).contains("synthetic shop");
        assertThatThrownBy(() -> provider.classifyWithDiagnostics(input, List.of("UNKNOWN"), java.time.Duration.ofSeconds(1), captured::set)).isInstanceOf(IllegalStateException.class);
        assertThat(captured.get().getFailureType()).isEqualTo("not_configured");
        assertThat(captured.get().getRequestBody()).isEmpty();
    }

    @Test void refusesNonFinalOrMissingContent() {
        for (var body : new String[]{"{\"stop_reason\":\"refusal\",\"content\":[]}", "{\"stop_reason\":\"max_tokens\",\"content\":[]}", "{\"stop_reason\":\"end_turn\",\"content\":[]}"})
            assertThatThrownBy(() -> provider.parseResponse(body, 1)).isInstanceOf(IllegalArgumentException.class);
    }

    @Test void matchesReorderedResultsByBatchId() throws Exception {
        var body = response(List.of(entry(1, "MERCHANT_LABEL_FOOD_SERVICE"),
                entry(0, "MERCHANT_LABEL_GROCERY_RETAILER")));
        var result = provider.parseResponse(body, 2);
        assertThat(result).extracting(MerchantLabelProvider.Suggestion::label)
                .containsExactly("MERCHANT_LABEL_GROCERY_RETAILER", "MERCHANT_LABEL_FOOD_SERVICE");
    }

    @Test void acceptsThinkingBeforeTheSingleStructuredTextBlock() throws Exception {
        var output = json.writeValueAsString(Map.of("results", List.of(entry(0, "MERCHANT_LABEL_GROCERY_RETAILER"))));
        var body = json.writeValueAsString(Map.of("stop_reason", "end_turn", "content", List.of(
                Map.of("type", "thinking", "thinking", "ignored"),
                Map.of("type", "redacted_thinking", "data", "ignored"),
                Map.of("type", "text", "text", output))));
        assertThat(provider.parseResponse(body, 1)).extracting(ClaudeMerchantLabelProvider.Suggestion::label)
                .containsExactly("MERCHANT_LABEL_GROCERY_RETAILER");
        var ambiguous = json.writeValueAsString(Map.of("stop_reason", "end_turn", "content", List.of(
                Map.of("type", "text", "text", output), Map.of("type", "text", "text", output))));
        assertThatThrownBy(() -> provider.parseResponse(ambiguous, 1)).isInstanceOf(IllegalArgumentException.class);
    }

    @Test void rejectsMissingDuplicateOrUnexpectedIds() throws Exception {
        var shop = entry(0, "MERCHANT_LABEL_GROCERY_RETAILER");
        var other = entry(2, "MERCHANT_LABEL_FOOD_SERVICE");
        for (var entries : List.of(List.of(shop), List.of(shop, shop), List.of(shop, other))) {
            var body = response(entries);
            assertThatThrownBy(() -> provider.parseResponse(body, 2))
                    .isInstanceOf(IllegalArgumentException.class);
        }
        var malformed = "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"text\",\"text\":\"{\\\"results\\\":[{\\\"label\\\":\\\"bad\\\"}]}\"}]}";
        assertThatThrownBy(() -> provider.parseResponse(malformed, 1)).isInstanceOf(IllegalArgumentException.class);
    }
}
