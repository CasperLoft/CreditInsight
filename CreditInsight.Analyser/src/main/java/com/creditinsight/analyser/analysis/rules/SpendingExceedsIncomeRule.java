package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.budget.Budgets;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import java.util.List;

/**
 * Raises {@code SPENDING_EXCEEDS_INCOME}, severity medium, per currency where income minus fixed costs minus variable
 * spending is below zero. A summary flag: it lists no transactions. Not raised without categorized income, nor when
 * fixed costs alone exceed income: {@code NEGATIVE_DISPOSABLE} covers that.
 */
public final class SpendingExceedsIncomeRule implements AnalysisRule {
    static final String CODE = "SPENDING_EXCEEDS_INCOME";

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        BudgetPeriod period = BudgetPeriod.of(transactions);
        return Budgets.calculate(transactions).stream()
                .filter(b -> b.incomeMinor() > 0 && b.disposableMinor() >= 0 && b.remainingMinor() < 0)
                .map(b -> new AnalysisFlag(CODE,
                        "Spending exceeds income by %s %s: income %s, fixed costs %s and other spending %s."
                                .formatted(period.amount(-b.remainingMinor(), b.currency()), period.unit(),
                                        period.amount(b.incomeMinor(), b.currency()),
                                        period.amount(b.fixedMinor(), b.currency()),
                                        period.amount(b.variableMinor(), b.currency())),
                        ("Rule SPENDING_EXCEEDS_INCOME: income minus fixed costs minus other spending is below zero (%s). "
                                + "Transfers between own accounts, refunds, winnings and loan payouts are not counted.")
                                .formatted(b.currency()),
                        FlagSeverity.MEDIUM, List.of()))
                .toList();
    }
}
