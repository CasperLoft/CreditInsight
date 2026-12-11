package com.creditinsight.analyser.analysis.model;

import java.util.Objects;

/** A transaction with the one category assigned to it. Rules read categories from here, never from the bank text. */
public record CategorizedTransaction(Transaction transaction, Category category) {
    public CategorizedTransaction {
        Objects.requireNonNull(transaction, "transaction");
        Objects.requireNonNull(category, "category");
    }

    public String transactionId() { return transaction.transactionId(); }
}
