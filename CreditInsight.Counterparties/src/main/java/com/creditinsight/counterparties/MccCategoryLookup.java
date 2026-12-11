package com.creditinsight.counterparties;

import com.creditinsight.counterparties.v1.MerchantLabel;
import com.creditinsight.counterparties.v1.VisaMccMatch;
import com.fasterxml.jackson.core.JsonParser;
import com.fasterxml.jackson.core.type.TypeReference;
import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.ObjectMapper;
import java.io.IOException;
import java.util.Collections;
import java.util.HashMap;
import java.util.Map;
import java.util.Optional;
import java.util.regex.Pattern;
import org.springframework.core.io.ClassPathResource;
import org.springframework.stereotype.Component;

@Component
final class MccCategoryLookup {
    private static final String CATALOGUE_RESOURCE = "visa-mcc-catalog.json";
    private static final String LABELS_RESOURCE = "mcc-merchant-labels.json";
    private static final Pattern FOUR_DIGITS = Pattern.compile("[0-9]{4}");

    private final Map<String, Match> entriesByCode;

    MccCategoryLookup() {
        var mapper = new ObjectMapper()
                .enable(JsonParser.Feature.STRICT_DUPLICATE_DETECTION)
                .enable(DeserializationFeature.FAIL_ON_TRAILING_TOKENS)
                .enable(DeserializationFeature.FAIL_ON_NUMBERS_FOR_ENUMS);
        var matches = new HashMap<String, Match>();
        try (var input = new ClassPathResource(CATALOGUE_RESOURCE).getInputStream();
             var labelsInput = new ClassPathResource(LABELS_RESOURCE).getInputStream()) {
            var labels = mapper.readValue(labelsInput, new TypeReference<Map<String, MerchantLabel>>() {});
            if (labels == null || labels.containsValue(null)
                    || labels.containsValue(MerchantLabel.MERCHANT_LABEL_UNSPECIFIED)
                    || labels.containsValue(MerchantLabel.MERCHANT_LABEL_UNKNOWN)
                    || labels.containsValue(MerchantLabel.UNRECOGNIZED)) {
                throw new IllegalArgumentException("Expected assigned merchant labels in " + LABELS_RESOURCE);
            }
            var catalogue = mapper.readTree(input);
            if (catalogue == null || !catalogue.isObject()) {
                throw new IllegalArgumentException("Expected a Visa catalogue object");
            }
            var edition = catalogue.path("source").path("edition").textValue();
            var entries = catalogue.path("entries");
            if (edition == null || edition.isBlank() || !entries.isArray() || entries.isEmpty()) {
                throw new IllegalArgumentException("Expected a Visa catalogue with an edition and entries");
            }
            for (var entry : entries) {
                var code = entry.path("code").textValue();
                var title = entry.path("title").textValue();
                var page = entry.path("pdfPage");
                if (code == null || !FOUR_DIGITS.matcher(code).matches()
                        || title == null || title.isBlank()
                        || !page.isIntegralNumber() || !page.canConvertToInt() || page.intValue() < 1) {
                    throw new IllegalArgumentException("Invalid Visa catalogue entry for MCC " + code);
                }
                var visaMatch = VisaMccMatch.newBuilder()
                        .setCode(code)
                        .setTitle(title)
                        .setPdfPage(page.intValue())
                        .setCatalogueEdition(edition)
                        .build();
                var label = labels.getOrDefault(code, MerchantLabel.MERCHANT_LABEL_UNKNOWN);
                if (matches.putIfAbsent(code, new Match(visaMatch, label)) != null) {
                    throw new IllegalArgumentException("Duplicate Visa catalogue entry for MCC " + code);
                }
            }
            if (!matches.keySet().containsAll(labels.keySet())) {
                labels.keySet().removeAll(matches.keySet());
                throw new IllegalArgumentException("Merchant labels refer to unlisted Visa codes: " + labels.keySet());
            }
        } catch (IOException | IllegalArgumentException exception) {
            throw new IllegalStateException("Could not load the Visa MCC catalogue and merchant labels", exception);
        }
        entriesByCode = Collections.unmodifiableMap(matches);
    }

    Optional<Match> find(String merchantCategoryCode) {
        return Optional.ofNullable(entriesByCode.get(merchantCategoryCode));
    }

    record Match(VisaMccMatch visaMatch, MerchantLabel merchantLabel) {}
}
