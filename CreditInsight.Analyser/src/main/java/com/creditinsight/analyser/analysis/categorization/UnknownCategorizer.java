package com.creditinsight.analyser.analysis.categorization;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import java.util.List;

/**
 * Categorizes every transaction as {@code UNKNOWN}. The default until a real categorization source is integrated
 * (CRED-36), so category rules run but never raise flags on guessed categories.
 */
public final class UnknownCategorizer implements TransactionCategorizer {
    @Override
    public List<CategorizedTransaction> categorize(List<Transaction> transactions) {
        return transactions.stream().map(t -> new CategorizedTransaction(t, Category.UNKNOWN)).toList();
    }
}
