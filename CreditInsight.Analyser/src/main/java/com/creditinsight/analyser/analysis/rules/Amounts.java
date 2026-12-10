package com.creditinsight.analyser.analysis.rules;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.util.Currency;

/** Formats minor-unit amounts for flag explanations, e.g. {@code 175050} DKK as {@code 1750.50 DKK}. */
final class Amounts {
    private Amounts() {
    }

    static String format(long amountMinor, String currency) {
        return BigDecimal.valueOf(amountMinor).movePointLeft(fractionDigits(currency)).toPlainString() + " " + currency;
    }

    /** Rounds to whole major units, for averages where øre would suggest false precision. */
    static String formatWhole(BigDecimal amountMinor, String currency) {
        return amountMinor.movePointLeft(fractionDigits(currency)).setScale(0, RoundingMode.HALF_UP).toPlainString()
                + " " + currency;
    }

    private static int fractionDigits(String currency) {
        try {
            return Math.max(Currency.getInstance(currency).getDefaultFractionDigits(), 0);
        } catch (IllegalArgumentException e) {
            return 2;
        }
    }
}
