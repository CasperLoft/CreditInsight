package com.creditinsight.analyser.analysis.model;

/**
 * The closed list of transaction categories, taxonomy version 2, from the Confluence page "Transaction categories and
 * analysis flags". Adding, removing or renaming a category raises the taxonomy version. {@link #UNKNOWN} means no
 * category could be assigned with confidence; rules must never treat it as any other category.
 */
public enum Category {
    // Income
    INCOME_SALARY,
    INCOME_PENSION,
    INCOME_STUDENT_GRANT,
    INCOME_UNEMPLOYMENT,
    INCOME_PUBLIC_BENEFIT,
    INCOME_CHILD_SUPPORT,
    INCOME_OTHER,
    // Not income
    TRANSFER_OWN_ACCOUNT,
    TRANSFER_PERSON,
    REFUND,
    TAX_REFUND,
    LOAN_PAYOUT,
    GAMBLING_WINNINGS,
    // Fixed costs
    HOUSING_RENT,
    HOUSING_MORTGAGE,
    UTILITIES,
    INSURANCE,
    CHILDCARE,
    TRANSPORT_FIXED,
    LOAN_REPAYMENT,
    CHILD_SUPPORT_PAID,
    TAX_PAYMENT,
    SUBSCRIPTION,
    // Variable spending
    GROCERIES,
    RESTAURANTS_AND_TAKEAWAY,
    SHOPPING,
    TRANSPORT_VARIABLE,
    LEISURE_AND_TRAVEL,
    CASH_WITHDRAWAL,
    OTHER_SPENDING,
    UNKNOWN,
    // Risk
    GAMBLING,
    QUICK_LOAN_REPAYMENT,
    BUY_NOW_PAY_LATER,
    DEBT_COLLECTION,
    PENALTY_FEES;

    /** True for the categories whose budget role is Income. Winnings, refunds and transfers are not income. */
    public boolean isIncome() {
        return name().startsWith("INCOME_");
    }
}
