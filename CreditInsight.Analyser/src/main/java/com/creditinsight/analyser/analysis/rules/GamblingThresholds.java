package com.creditinsight.analyser.analysis.rules;

/**
 * Named thresholds for the {@code GAMBLING} flag's severity. The values are provisional: they are open on the
 * Confluence page "Transaction categories and analysis flags" and were chosen against the Mock ASPSP personas.
 *
 * @param shareMediumPct      medium at this share of income spent on gambling, in percent
 * @param shareHighPct        high at this share of income, in percent
 * @param daysPerMonthMedium  medium at this many distinct gambling days per month on average
 * @param repeatDepositCount  a day with this many deposits or more is a repeat-deposit day
 * @param repeatDaysHigh      high at this many repeat-deposit days
 * @param trendHigh           high when spending in the last third of the period is this many times the first third,
 *                            but only once another criterion has already raised the severity to medium
 */
public record GamblingThresholds(
        double shareMediumPct, double shareHighPct, double daysPerMonthMedium,
        int repeatDepositCount, int repeatDaysHigh, double trendHigh) {

    public static final GamblingThresholds PROVISIONAL = new GamblingThresholds(5, 15, 5, 3, 3, 2);
}
