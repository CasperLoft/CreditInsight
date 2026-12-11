package com.creditinsight.analyser.analysis.model;

/**
 * The budget of one currency over the analysed period, in minor units: credits in an Income category, debits in a
 * Fixed category, and debits in a Variable category (including {@code UNKNOWN}). Excluded categories, such as transfers
 * between the applicant's own accounts, refunds and winnings, count nowhere. {@code unrecognizedCreditMinor} is the sum
 * of {@code UNKNOWN} credits: money in that may be income the categorizer missed.
 */
public record CurrencyBudget(
        String currency, long incomeMinor, long fixedMinor, long variableMinor, long unrecognizedCreditMinor) {

    /** Income minus fixed costs. */
    public long disposableMinor() {
        return Math.subtractExact(incomeMinor, fixedMinor);
    }

    /** Income minus fixed costs minus variable spending: what is left after all spending. */
    public long remainingMinor() {
        return Math.subtractExact(disposableMinor(), variableMinor);
    }
}
