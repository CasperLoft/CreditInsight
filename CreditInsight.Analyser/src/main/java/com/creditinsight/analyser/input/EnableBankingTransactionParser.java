package com.creditinsight.analyser.input;

import com.creditinsight.analyser.analysis.Transaction;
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

    public List<Transaction> parse(String json) {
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
        List<Transaction> result = new ArrayList<>();
        for (JsonNode account : array(root, "accounts")) {
            String accountId = requiredText(account, "accountId");
            JsonNode pages = array(account, "rawProviderResponsePages");
            for (int pageIndex = 0; pageIndex < pages.size(); pageIndex++) {
                JsonNode transactions = array(pages.get(pageIndex), "transactions");
                for (int index = 0; index < transactions.size(); index++) {
                    result.add(transaction(accountId, pageIndex, index, transactions.get(index)));
                }
            }
        }
        return List.copyOf(result);
    }

    private Transaction transaction(String accountId, int page, int index, JsonNode node) {
        JsonNode amountNode = node.path("transaction_amount");
        String amountText = requiredText(amountNode, "amount");
        BigDecimal amount;
        try {
            amount = new BigDecimal(amountText);
        } catch (NumberFormatException e) {
            throw invalid("transaction amount must be a decimal");
        }
        String direction = requiredText(node, "credit_debit_indicator");
        if (!direction.equals("CRDT") && !direction.equals("DBIT")) {
            throw invalid("credit_debit_indicator must be CRDT or DBIT");
        }
        return new Transaction(accountId, optionalText(node, "entry_reference"), page, index,
                amount, requiredText(amountNode, "currency"), direction,
                date(node, "booking_date"), date(node, "transaction_date"), date(node, "value_date"),
                remittance(node));
    }

    private static JsonNode array(JsonNode parent, String name) {
        JsonNode value = parent.path(name);
        if (!value.isArray()) {
            throw invalid(name + " must be an array");
        }
        return value;
    }

    private static String requiredText(JsonNode parent, String name) {
        JsonNode value = parent.path(name);
        if (!value.isTextual() || value.textValue().isBlank()) {
            throw invalid(name + " must be a nonblank string");
        }
        return value.textValue();
    }

    private static String optionalText(JsonNode parent, String name) {
        JsonNode value = parent.path(name);
        if (value.isMissingNode() || value.isNull()) return null;
        if (!value.isTextual()) throw invalid(name + " must be a string");
        return value.textValue().isBlank() ? null : value.textValue();
    }

    private static LocalDate date(JsonNode parent, String name) {
        String value = optionalText(parent, name);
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

    private static List<String> remittance(JsonNode node) {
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
