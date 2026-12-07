package com.creditinsight.analyser.analysis.model;

import java.time.LocalDate;
import java.util.List;

/**
 * A normalized, provider-neutral bank transaction, as supplied by the .NET API. {@code transactionId} is the stable ID
 * that flags refer to. {@code amountMinor} is absolute; the sign is in {@code direction}. {@code merchantCategoryCode}
 * is the ISO 18245 code (four digits), usually present on card payments only. Optional values are null.
 */
public record Transaction(
        String transactionId, String accountId, String entryReference,
        long amountMinor, String currency, TransactionDirection direction,
        LocalDate bookingDate, LocalDate transactionDate, LocalDate valueDate,
        String counterparty, List<String> remittanceInformation, String merchantCategoryCode) {

    public Transaction {
        remittanceInformation = List.copyOf(remittanceInformation);
    }
}
