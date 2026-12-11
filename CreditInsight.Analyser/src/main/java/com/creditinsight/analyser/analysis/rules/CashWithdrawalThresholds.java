package com.creditinsight.analyser.analysis.rules;

/**
 * Named threshold for {@code HIGH_CASH_WITHDRAWAL}. Provisional: open on the Confluence page "Transaction categories and
 * analysis flags".
 *
 * <p>Set from Danish payment habits rather than from the test personas. Danmarks Nationalbank put cash at about 7% of
 * the value of payments in physical trade in 2025, and below 8% of the value of payments in physical trade and between
 * private individuals in 2023. Physical trade is only part of an applicant's spending, which also holds rent, bills and
 * online shopping, so a typical Danish applicant withdraws well under 7% of their spending in cash. 15% is about twice
 * the national share of physical-trade payments.
 *
 * @param cashSharePct {@code HIGH_CASH_WITHDRAWAL} is raised when cash withdrawals exceed this share of spending (fixed
 *                     costs plus variable spending), in percent
 */
public record CashWithdrawalThresholds(double cashSharePct) {

    public static final CashWithdrawalThresholds PROVISIONAL = new CashWithdrawalThresholds(15);
}
