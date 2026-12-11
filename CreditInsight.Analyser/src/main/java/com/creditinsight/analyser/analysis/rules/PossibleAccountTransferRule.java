package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import java.util.List;
import java.util.Locale;

/** Flags descriptions that may indicate a transfer requiring review. */
public final class PossibleAccountTransferRule implements AnalysisRule {
    private static final String INDICATOR = "overførsel, konto nr";
    private static final String CODE = "POSSIBLE_ACCOUNT_TRANSFER";

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        return transactions.stream()
                .filter(this::matches)
                .map(this::createFlag)
                .toList();
    }

    private boolean matches(CategorizedTransaction transaction) {
        return transaction.transaction().remittanceInformation().stream()
                .anyMatch(text -> text.toLowerCase(Locale.ROOT).contains(INDICATOR));
    }

    private AnalysisFlag createFlag(CategorizedTransaction transaction) {
        return new AnalysisFlag(CODE,
                ("The description suggests a transfer between accounts, possibly the applicant's own.\n"
                        + "Check whether it is income or only money moved between own accounts."),
                "The description contains \"overførsel, konto nr\" (transfer, account number).",
                FlagSeverity.MEDIUM, List.of(transaction.transactionId()));
    }
}
