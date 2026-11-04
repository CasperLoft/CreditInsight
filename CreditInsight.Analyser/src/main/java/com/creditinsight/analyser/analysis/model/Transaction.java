package com.creditinsight.analyser.analysis.model;

import java.math.BigDecimal;
import java.time.LocalDate;
import java.util.List;

/** A transaction and its location in the supplied analysis input. */
public record Transaction(
        String accountId, String entryReference, int pageIndex, int transactionIndex,
        BigDecimal amount, String currency, String creditDebitIndicator,
        LocalDate bookingDate, LocalDate transactionDate, LocalDate valueDate,
        List<String> remittanceInformation) {

    public Transaction {
        remittanceInformation = List.copyOf(remittanceInformation);
    }
}
