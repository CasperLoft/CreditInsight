package com.creditinsight.analyser.analysis.model;

/** Where a category's amount counts in the budget. */
public enum BudgetRole {
    /** Money in that the applicant can expect again. */
    INCOME,
    /** Recurring obligations the applicant cannot easily stop. */
    FIXED,
    /** Spending the applicant controls month to month. */
    VARIABLE,
    /** Money that moves without changing the applicant's economy. */
    EXCLUDED
}
