package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.budget.Budgets;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.BudgetRole;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.CurrencyBudget;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.Objects;

/**
 * Raises {@code NEGATIVE_DISPOSABLE}, severity high, per currency whose fixed costs exceed its income. Lists the
 * fixed-cost transactions in that currency. Not raised without categorized income in the currency, since an income the
 * categorizer missed would make every budget look negative. Low when income may be incomplete
 * ({@link BudgetThresholds#unrecognizedCreditPct()}).
 */
public final class NegativeDisposableRule implements AnalysisRule {
    static final String CODE = "NEGATIVE_DISPOSABLE";

    private final BudgetThresholds thresholds;

    public NegativeDisposableRule(BudgetThresholds thresholds) {
        this.thresholds = Objects.requireNonNull(thresholds, "thresholds");
    }

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        BudgetPeriod period = BudgetPeriod.of(transactions);
        return Budgets.calculate(transactions).stream()
                .filter(b -> b.incomeMinor() > 0 && b.disposableMinor() < 0)
                .map(b -> new AnalysisFlag(CODE,
                        ("Fixed costs such as rent, utilities and insurance are higher than income: about %s against "
                                + "income of %s %s.\nThat is a shortfall of about %s %s before any other spending.")
                                .formatted(period.amount(b.fixedMinor(), b.currency()),
                                        period.amount(b.incomeMinor(), b.currency()), period.unit(),
                                        period.amount(-b.disposableMinor(), b.currency()), period.unit())
                                + IncomeCaveat.explanation(b, thresholds, period),
                        "Income does not cover fixed costs (%s).".formatted(b.currency())
                                + IncomeCaveat.reason(b, thresholds, FlagSeverity.HIGH),
                        IncomeCaveat.severity(b, thresholds, FlagSeverity.HIGH), fixedCostIds(transactions, b)))
                .toList();
    }

    static List<String> fixedCostIds(List<CategorizedTransaction> transactions, CurrencyBudget budget) {
        return transactions.stream()
                .filter(t -> t.transaction().direction() == TransactionDirection.DEBIT
                        && t.category().role() == BudgetRole.FIXED
                        && t.transaction().currency().equals(budget.currency()))
                .map(CategorizedTransaction::transactionId).toList();
    }
}
