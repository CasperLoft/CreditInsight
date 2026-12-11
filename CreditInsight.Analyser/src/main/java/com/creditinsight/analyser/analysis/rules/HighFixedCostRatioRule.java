package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.budget.Budgets;
import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import java.util.List;
import java.util.Objects;

/**
 * Raises {@code HIGH_FIXED_COST_RATIO}, severity medium, per currency whose fixed costs exceed
 * {@code fixedCostSharePct} of its income, and lists the fixed-cost transactions. Not raised without categorized income,
 * nor when fixed costs exceed income: {@code NEGATIVE_DISPOSABLE} covers that. Low when income may be incomplete
 * ({@link BudgetThresholds#unrecognizedCreditPct()}).
 */
public final class HighFixedCostRatioRule implements AnalysisRule {
    static final String CODE = "HIGH_FIXED_COST_RATIO";

    private final BudgetThresholds thresholds;

    public HighFixedCostRatioRule(BudgetThresholds thresholds) {
        this.thresholds = Objects.requireNonNull(thresholds, "thresholds");
    }

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        BudgetPeriod period = BudgetPeriod.of(transactions);
        return Budgets.calculate(transactions).stream()
                .filter(b -> b.incomeMinor() > 0 && b.disposableMinor() >= 0)
                .filter(b -> share(b.fixedMinor(), b.incomeMinor()) > thresholds.fixedCostSharePct())
                .map(b -> {
                    String share = Amounts.percent(share(b.fixedMinor(), b.incomeMinor()));
                    return new AnalysisFlag(CODE,
                            ("Fixed costs such as rent, utilities and insurance take %s of income: about %s of %s %s.\n"
                                    + "That leaves about %s %s for everything else.")
                                    .formatted(share, period.amount(b.fixedMinor(), b.currency()),
                                            period.amount(b.incomeMinor(), b.currency()), period.unit(),
                                            period.amount(b.disposableMinor(), b.currency()), period.unit())
                                    + IncomeCaveat.explanation(b, thresholds, period),
                            "Fixed costs are more than %s%% of income: %s (%s).\nThis threshold is provisional."
                                    .formatted(Amounts.number(thresholds.fixedCostSharePct()), share, b.currency())
                                    + IncomeCaveat.reason(b, thresholds, FlagSeverity.MEDIUM),
                            IncomeCaveat.severity(b, thresholds, FlagSeverity.MEDIUM), NegativeDisposableRule.fixedCostIds(transactions, b));
                })
                .toList();
    }

    private static double share(long part, long whole) {
        return 100.0 * part / whole;
    }
}
