package com.creditinsight.analyser.analysis.model;

/**
 * Money in and out of the analysed accounts in one currency, in minor units of {@code currency}. Both totals are
 * non-negative: {@code totalOutMinor} is the sum of debits as a positive number. {@code discretionaryMinor} is what is
 * left to spend, {@code totalInMinor - totalOutMinor}; fixed expenses are not yet categorized, so for now it is the net
 * cash flow, and negative when more went out than came in.
 */
public record CurrencyTotal(String currency, long totalInMinor, long totalOutMinor, long discretionaryMinor) {
}
