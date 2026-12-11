package com.creditinsight.analyser.analysis.model;

/**
 * The closed list of transaction categories, taxonomy version 2, from the Confluence page "Transaction categories and
 * analysis flags", each with its budget role. Adding, removing or renaming a category raises the taxonomy version.
 * {@link #UNKNOWN} means no category could be assigned with confidence; rules must never treat it as any other
 * category.
 */
public enum Category {
    // Income
    INCOME_SALARY(BudgetRole.INCOME),
    INCOME_PENSION(BudgetRole.INCOME),
    INCOME_STUDENT_GRANT(BudgetRole.INCOME),
    INCOME_UNEMPLOYMENT(BudgetRole.INCOME),
    INCOME_PUBLIC_BENEFIT(BudgetRole.INCOME),
    INCOME_CHILD_SUPPORT(BudgetRole.INCOME),
    INCOME_OTHER(BudgetRole.INCOME),
    // Not income
    TRANSFER_OWN_ACCOUNT(BudgetRole.EXCLUDED),
    TRANSFER_PERSON(BudgetRole.EXCLUDED),
    REFUND(BudgetRole.EXCLUDED),
    TAX_REFUND(BudgetRole.EXCLUDED),
    LOAN_PAYOUT(BudgetRole.EXCLUDED),
    GAMBLING_WINNINGS(BudgetRole.EXCLUDED),
    // Fixed costs
    HOUSING_RENT(BudgetRole.FIXED),
    HOUSING_MORTGAGE(BudgetRole.FIXED),
    UTILITIES(BudgetRole.FIXED),
    INSURANCE(BudgetRole.FIXED),
    CHILDCARE(BudgetRole.FIXED),
    TRANSPORT_FIXED(BudgetRole.FIXED),
    LOAN_REPAYMENT(BudgetRole.FIXED),
    CHILD_SUPPORT_PAID(BudgetRole.FIXED),
    TAX_PAYMENT(BudgetRole.FIXED),
    SUBSCRIPTION(BudgetRole.FIXED),
    // Variable spending
    GROCERIES(BudgetRole.VARIABLE),
    RESTAURANTS_AND_TAKEAWAY(BudgetRole.VARIABLE),
    SHOPPING(BudgetRole.VARIABLE),
    TRANSPORT_VARIABLE(BudgetRole.VARIABLE),
    LEISURE_AND_TRAVEL(BudgetRole.VARIABLE),
    CASH_WITHDRAWAL(BudgetRole.VARIABLE),
    OTHER_SPENDING(BudgetRole.VARIABLE),
    UNKNOWN(BudgetRole.VARIABLE),
    // Risk
    GAMBLING(BudgetRole.VARIABLE),
    QUICK_LOAN_REPAYMENT(BudgetRole.FIXED),
    BUY_NOW_PAY_LATER(BudgetRole.FIXED),
    DEBT_COLLECTION(BudgetRole.FIXED),
    PENALTY_FEES(BudgetRole.VARIABLE);

    private final BudgetRole role;

    Category(BudgetRole role) {
        this.role = role;
    }

    /**
     * Where the category counts in the budget. {@code UNKNOWN} is Variable, but an {@code UNKNOWN} credit never counts
     * as income: only a credit in an Income category does.
     */
    public BudgetRole role() {
        return role;
    }

    /** True for the categories whose budget role is Income. Winnings, refunds and transfers are not income. */
    public boolean isIncome() {
        return role == BudgetRole.INCOME;
    }
}
