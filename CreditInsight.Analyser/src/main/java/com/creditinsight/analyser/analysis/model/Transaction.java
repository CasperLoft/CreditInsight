package com.creditinsight.analyser.analysis.model;

import java.time.LocalDate;
import java.util.List;
import java.util.Objects;
import java.util.stream.Stream;

/**
 * A normalized, provider-neutral bank transaction, as supplied by the .NET API. {@code transactionId} is the stable ID
 * that flags refer to. {@code amountMinor} is absolute; the sign is in {@code direction}. Optional values are null.
 */
public record Transaction(
        String transactionId, String accountId, String entryReference,
        long amountMinor, String currency, TransactionDirection direction,
        LocalDate bookingDate, LocalDate transactionDate, LocalDate valueDate,
        String counterparty, List<String> remittanceInformation) {

    public Transaction {
        remittanceInformation = List.copyOf(remittanceInformation);
    }

    /** The booking date, else the transaction date, else the value date; null when the bank supplied none. */
    public LocalDate date() {
        return Stream.of(bookingDate, transactionDate, valueDate).filter(Objects::nonNull).findFirst().orElse(null);
    }
}
