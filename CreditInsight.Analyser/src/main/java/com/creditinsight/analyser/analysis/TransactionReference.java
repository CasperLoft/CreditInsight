package com.creditinsight.analyser.analysis;

/** Identifies a transaction within an analysis input. Positions refer to the unchanged input. */
public record TransactionReference(String accountId, String entryReference, int pageIndex, int transactionIndex) {
}
