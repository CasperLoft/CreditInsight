package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.budget.Budgets;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import java.util.List;
import java.util.Objects;

/**
 * Raises {@code SPENDING_EXCEEDS_INCOME}, severity medium, per currency where income minus fixed costs minus variable
 * spending is below zero. A summary flag: it lists no transactions. Not raised without categorized income, nor when
 * fixed costs alone exceed income: {@code NEGATIVE_DISPOSABLE} covers that. Low when income may be incomplete
 * ({@link BudgetThresholds#unrecognizedCreditPct()}).
 */
public final class SpendingExceedsIncomeRule implements AnalysisRule {
    static final String CODE = "SPENDING_EXCEEDS_INCOME";

    private final BudgetThresholds thresholds;

    public SpendingExceedsIncomeRule(BudgetThresholds thresholds) {
        this.thresholds = Objects.requireNonNull(thresholds, "thresholds");
    }

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        BudgetPeriod period = BudgetPeriod.of(transactions);
        return Budgets.calculate(transactions).stream()
                .filter(b -> b.incomeMinor() > 0 && b.disposableMinor() >= 0 && b.remainingMinor() < 0)
                .map(b -> new AnalysisFlag(CODE,
                        ("Spending is higher than income by about %s %s.\n"
                                + "Income about %s, fixed costs %s and other spending %s, all %s.")
                                .formatted(period.amount(-b.remainingMinor(), b.currency()), period.unit(),
                                        period.amount(b.incomeMinor(), b.currency()),
                                        period.amount(b.fixedMinor(), b.currency()),
                                        period.amount(b.variableMinor(), b.currency()), period.unit())
                                + IncomeCaveat.explanation(b, thresholds, period),
                        ("Income does not cover fixed costs plus other spending (%s).\n"
                                + "Transfers between own accounts, refunds, gambling winnings and loan payouts do not "
                                + "count as income.")
                                .formatted(b.currency()) + IncomeCaveat.reason(b, thresholds, FlagSeverity.MEDIUM),
                        IncomeCaveat.severity(b, thresholds, FlagSeverity.MEDIUM), List.of()))
                .toList();
    }
}
