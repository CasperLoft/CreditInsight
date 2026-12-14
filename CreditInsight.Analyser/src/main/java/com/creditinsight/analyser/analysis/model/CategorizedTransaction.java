package com.creditinsight.analyser.analysis.model;

import java.util.Objects;

/** A transaction with the one category assigned to it. Rules read categories from here, never from the bank text. */
public record CategorizedTransaction(Transaction transaction, Category category, CategoryAssignmentSource source) {
    public CategorizedTransaction(Transaction transaction, Category category) {
        this(transaction, category, category == Category.UNKNOWN ? CategoryAssignmentSource.UNKNOWN : CategoryAssignmentSource.RULE);
    }

    public CategorizedTransaction {
        Objects.requireNonNull(transaction, "transaction");
        Objects.requireNonNull(category, "category");
        Objects.requireNonNull(source, "source");
    }

    public String transactionId() { return transaction.transactionId(); }
}
