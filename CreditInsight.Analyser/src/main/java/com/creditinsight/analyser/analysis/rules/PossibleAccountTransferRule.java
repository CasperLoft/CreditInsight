package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionReference;
import java.util.List;
import java.util.Locale;

/** Flags descriptions that may indicate a transfer requiring review. */
public final class PossibleAccountTransferRule implements AnalysisRule {
    private static final String INDICATOR = "overførsel, konto nr";
    private static final String CODE = "POSSIBLE_ACCOUNT_TRANSFER";

    @Override
    public List<AnalysisFlag> evaluate(List<Transaction> transactions) {
        return transactions.stream()
                .filter(this::matches)
                .map(this::createFlag)
                .toList();
    }

    private boolean matches(Transaction transaction) {
        return transaction.remittanceInformation().stream()
                .anyMatch(text -> text.toLowerCase(Locale.ROOT).contains(INDICATOR));
    }

    private AnalysisFlag createFlag(Transaction transaction) {
        return new AnalysisFlag(CODE,
                "The transaction description indicates a possible account transfer; review it.",
                "Remittance information contains 'overførsel, konto nr' (case-insensitive).",
                new TransactionReference(transaction.accountId(), transaction.entryReference(),
                        transaction.pageIndex(), transaction.transactionIndex()));
    }
}
