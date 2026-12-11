package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.CurrencyBudget;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import java.util.Locale;

/**
 * The wording and severity of a budget flag whose income may be incomplete: credits the categorizer did not recognize
 * may be income, such as a pension or a second salary, so a comparison with recognized income may overstate the risk.
 */
final class IncomeCaveat {
    private IncomeCaveat() {
    }

    static boolean applies(CurrencyBudget budget, BudgetThresholds thresholds) {
        return thresholds.incomeMayBeIncomplete(budget.incomeMinor(), budget.unrecognizedCreditMinor());
    }

    static FlagSeverity severity(CurrencyBudget budget, BudgetThresholds thresholds, FlagSeverity severity) {
        return applies(budget, thresholds) ? FlagSeverity.LOW : severity;
    }

    /** Appended to the explanation, or empty. */
    static String explanation(CurrencyBudget budget, BudgetThresholds thresholds, BudgetPeriod period) {
        return !applies(budget, thresholds) ? "" : " Income may be incomplete: another %s %s came in that was not recognized as income."
                .formatted(period.amount(budget.unrecognizedCreditMinor(), budget.currency()), period.unit());
    }

    /** Appended to the reason, or empty. */
    static String reason(CurrencyBudget budget, BudgetThresholds thresholds, FlagSeverity severity) {
        return !applies(budget, thresholds) ? "" : " Severity LOW instead of %s: unrecognized credits are %s of income, ≥ %s%%."
                .formatted(severity, String.format(Locale.ROOT, "%.1f%%",
                                100.0 * budget.unrecognizedCreditMinor() / budget.incomeMinor()),
                        HighFixedCostRatioRule.num(thresholds.unrecognizedCreditPct()));
    }
}
