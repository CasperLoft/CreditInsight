package com.creditinsight.analyser.analysis.rules;

/**
 * Named thresholds for the budget flags. Provisional: open on the Confluence page "Transaction categories and analysis
 * flags".
 *
 * @param fixedCostSharePct     {@code HIGH_FIXED_COST_RATIO} is raised when fixed costs exceed this share of income, in
 *                              percent
 * @param unrecognizedCreditPct income may be incomplete when credits the categorizer did not recognize reach this share
 *                              of recognized income, in percent. Flags that compare with income are then Low.
 */
public record BudgetThresholds(double fixedCostSharePct, double unrecognizedCreditPct) {

    public static final BudgetThresholds PROVISIONAL = new BudgetThresholds(50, 10);

    /** Whether unrecognized credits are large enough that recognized income may understate the real income. */
    public boolean incomeMayBeIncomplete(long incomeMinor, long unrecognizedCreditMinor) {
        return unrecognizedCreditMinor > 0 && 100.0 * unrecognizedCreditMinor >= unrecognizedCreditPct * incomeMinor;
    }
}
