package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.budget.Budgets;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.Locale;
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
                    String share = String.format(Locale.ROOT, "%.1f%%", 100.0 * cash / spending);
                    flags.accept(new AnalysisFlag(CODE,
                            "Cash withdrawals take %s of spending: %s of %s %s, in %d withdrawal%s."
                                    .formatted(share, period.amount(cash, budget.currency()),
                                            period.amount(spending, budget.currency()), period.unit(),
                                            withdrawals.size(), withdrawals.size() == 1 ? "" : "s"),
                            "Rule HIGH_CASH_WITHDRAWAL: cash withdrawals %s of spending > %s%% (%s). Threshold is provisional."
                                    .formatted(share, HighFixedCostRatioRule.num(thresholds.cashSharePct()),
                                            budget.currency()),
                            FlagSeverity.LOW,
                            withdrawals.stream().map(CategorizedTransaction::transactionId).toList()));
                })
                .toList();
    }
}
