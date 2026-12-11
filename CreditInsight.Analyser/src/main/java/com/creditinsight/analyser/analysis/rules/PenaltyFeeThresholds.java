package com.creditinsight.analyser.analysis.rules;

/**
 * Named threshold for {@code PENALTY_FEES}. Provisional: open on the Confluence page "Transaction categories and
 * analysis flags".
 *
 * <p>Set from Danish law rather than from the test personas. Renteloven § 9 b allows a creditor to charge a reminder
 * fee for at most three reminders about the same claim, sent at least 10 days apart. Three penalty fees in the period
 * is therefore as many as one claim can collect before it goes to inkasso, or misses spread over several bills.
 *
 * @param penaltyFeeCount {@code PENALTY_FEES} is raised when the period holds at least this many penalty fees
 */
public record PenaltyFeeThresholds(int penaltyFeeCount) {

    public static final PenaltyFeeThresholds PROVISIONAL = new PenaltyFeeThresholds(3);
}
