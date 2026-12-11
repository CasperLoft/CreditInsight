package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.budget.Budgets;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.Objects;

/**
 * Raises {@code HIGH_CASH_WITHDRAWAL}, severity low, per currency whose {@code CASH_WITHDRAWAL} debits exceed
 * {@code cashSharePct} of spending (fixed costs plus variable spending), and lists those withdrawals. Cash hides where
 * the money went; the flag says only that a large share of spending cannot be followed.
 */
public final class HighCashWithdrawalRule implements AnalysisRule {
    static final String CODE = "HIGH_CASH_WITHDRAWAL";

    private final CashWithdrawalThresholds thresholds;

    public HighCashWithdrawalRule(CashWithdrawalThresholds thresholds) {
        this.thresholds = Objects.requireNonNull(thresholds, "thresholds");
    }

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        BudgetPeriod period = BudgetPeriod.of(transactions);
        return Budgets.calculate(transactions).stream()
                .<AnalysisFlag>mapMulti((budget, flags) -> {
                    long spending = Math.addExact(budget.fixedMinor(), budget.variableMinor());
                    List<CategorizedTransaction> withdrawals = transactions.stream()
                            .filter(t -> t.category() == Category.CASH_WITHDRAWAL
                                    && t.transaction().direction() == TransactionDirection.DEBIT
                                    && t.transaction().currency().equals(budget.currency()))
                            .toList();
                    long cash = withdrawals.stream().mapToLong(t -> t.transaction().amountMinor())
                            .reduce(0, Math::addExact);
                    if (spending == 0 || 100.0 * cash / spending <= thresholds.cashSharePct()) {
                        return;
                    }
                    String share = Amounts.percent(100.0 * cash / spending);
                    flags.accept(new AnalysisFlag(CODE,
                            ("%s of spending is taken out as cash: about %s of %s %s.\n"
                                    + "%s in the period. Cash spending cannot be checked against categories.")
                                    .formatted(share, period.amount(cash, budget.currency()),
                                            period.amount(spending, budget.currency()), period.unit(),
                                            Amounts.plural(withdrawals.size(), "cash withdrawal", "cash withdrawals")),
                            "More than %s%% of spending is taken out as cash: %s (%s).\nThis threshold is provisional."
                                    .formatted(Amounts.number(thresholds.cashSharePct()), share, budget.currency()),
                            FlagSeverity.LOW,
                            withdrawals.stream().map(CategorizedTransaction::transactionId).toList()));
                })
                .toList();
    }
}
