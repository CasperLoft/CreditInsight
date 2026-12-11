package com.creditinsight.analyser.analysis.categorization;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Transaction;
import java.util.List;

/**
 * Assigns each transaction exactly one category. The boundary between the rules and wherever categories come from
 * (an MCC lookup, the Counterparties service, categories sent by the API): the rules depend only on this interface.
 *
 * <p>Returns one result per input transaction, in the same order. A transaction that cannot be categorized with
 * confidence gets {@code UNKNOWN}; an implementation never guesses.
 */
public interface TransactionCategorizer {
    List<CategorizedTransaction> categorize(List<Transaction> transactions);
}
