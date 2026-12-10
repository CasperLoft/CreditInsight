package com.creditinsight.analyser.analysis.rules;

/**
 * Named thresholds for the budget flags. Provisional: open on the Confluence page "Transaction categories and analysis
 * flags".
 *
 * @param fixedCostSharePct {@code HIGH_FIXED_COST_RATIO} is raised when fixed costs exceed this share of income, in
 *                          percent
 */
public record BudgetThresholds(double fixedCostSharePct) {

    public static final BudgetThresholds PROVISIONAL = new BudgetThresholds(50);
}
