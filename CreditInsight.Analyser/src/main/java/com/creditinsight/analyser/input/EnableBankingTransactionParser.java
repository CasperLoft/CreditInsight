package com.creditinsight.analyser.input;

import com.creditinsight.analyser.analysis.model.Transaction;
import com.fasterxml.jackson.core.JsonProcessingException;
import com.fasterxml.jackson.databind.JsonNode;
import com.fasterxml.jackson.databind.DeserializationFeature;
import com.fasterxml.jackson.databind.ObjectMapper;
import java.math.BigDecimal;
import java.time.DateTimeException;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;

/** Converts complete Enable Banking response payloads into shared analysis transactions. */
public final class EnableBankingTransactionParser {
    private final ObjectMapper mapper = new ObjectMapper().enable(DeserializationFeature.FAIL_ON_TRAILING_TOKENS);

    public List<Transaction> parse(List<ProviderPage> pages) {
        List<Transaction> result = new ArrayList<>();
        for (ProviderPage page : pages) {
            if (page.accountId() == null || page.accountId().isBlank() || page.pageOrder() < 0) {
                throw invalid("account ID and non-negative page order are required");
            }
            JsonNode root = readJson(page.rawJson());
            JsonNode transactions = requireArray(root, "transactions");
            for (int index = 0; index < transactions.size(); index++) {
                result.add(parseTransaction(page.accountId(), page.pageOrder(), index, transactions.get(index)));
            }
        }
        return List.copyOf(result);
    }

    public List<Transaction> parse(String json) {
        JsonNode root = readJson(json);
        List<Transaction> result = new ArrayList<>();
        for (JsonNode account : requireArray(root, "accounts")) {
            String accountId = requireText(account, "accountId");
            JsonNode pages = requireArray(account, "rawProviderResponsePages");
            for (int pageIndex = 0; pageIndex < pages.size(); pageIndex++) {
                JsonNode transactions = requireArray(pages.get(pageIndex), "transactions");
                for (int index = 0; index < transactions.size(); index++) {
                    result.add(parseTransaction(accountId, pageIndex, index, transactions.get(index)));
                }
            }
        }
        return List.copyOf(result);
    }

    private JsonNode readJson(String json) {
        if (json == null) {
            throw invalid("payload must be valid JSON");
        }
        final JsonNode root;
        try {
            root = mapper.readTree(json);
        } catch (JsonProcessingException e) {
            throw invalid("payload must be valid JSON");
        }
        if (root == null || !root.isObject()) {
            throw invalid("payload must be an object");
        }
        return root;
    }

    private Transaction parseTransaction(String accountId, int page, int index, JsonNode node) {
        JsonNode amountNode = node.path("transaction_amount");
        String amountText = requireText(amountNode, "amount");
        BigDecimal amount;
        try {
            amount = new BigDecimal(amountText);
        } catch (NumberFormatException e) {
            throw invalid("transaction amount must be a decimal");
        }
        String direction = requireText(node, "credit_debit_indicator");
        if (!direction.equals("CRDT") && !direction.equals("DBIT")) {
            throw invalid("credit_debit_indicator must be CRDT or DBIT");
        }
        return new Transaction(accountId, readOptionalText(node, "entry_reference"), page, index,
                amount, requireText(amountNode, "currency"), direction,
                parseOptionalDate(node, "booking_date"), parseOptionalDate(node, "transaction_date"), parseOptionalDate(node, "value_date"),
                parseRemittanceInformation(node));
    }

    private static JsonNode requireArray(JsonNode parent, String name) {
        JsonNode value = parent.path(name);
        if (!value.isArray()) {
            throw invalid(name + " must be an array");
        }
        return value;
    }

    private static String requireText(JsonNode parent, String name) {
        JsonNode value = parent.path(name);
        if (!value.isTextual() || value.textValue().isBlank()) {
            throw invalid(name + " must be a nonblank string");
        }
        return value.textValue();
    }

    private static String readOptionalText(JsonNode parent, String name) {
        JsonNode value = parent.path(name);
        if (value.isMissingNode() || value.isNull()) return null;
        if (!value.isTextual()) throw invalid(name + " must be a string");
        return value.textValue().isBlank() ? null : value.textValue();
    }

    private static LocalDate parseOptionalDate(JsonNode parent, String name) {
        String value = readOptionalText(parent, name);
        if (value == null) {
            if (parent.hasNonNull(name)) throw invalid(name + " must be a valid date");
            return null;
        }
        try {
            return LocalDate.parse(value);
        } catch (DateTimeException e) {
            throw invalid(name + " must be a valid date");
        }
    }

    private static List<String> parseRemittanceInformation(JsonNode node) {
        JsonNode value = node.path("remittance_information");
        if (value.isMissingNode() || value.isNull()) return List.of();
        if (!value.isArray()) throw invalid("remittance_information must be an array of strings");
        List<String> result = new ArrayList<>();
        for (JsonNode item : value) {
            if (!item.isTextual()) throw invalid("remittance_information must be an array of strings");
            result.add(item.textValue());
        }
        return result;
    }

    private static TransactionParsingException invalid(String detail) {
        return new TransactionParsingException("Invalid analysis input: " + detail);
    }
}
