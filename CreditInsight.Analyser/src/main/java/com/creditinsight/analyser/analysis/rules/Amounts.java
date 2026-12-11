package com.creditinsight.analyser.analysis.rules;

import java.math.BigDecimal;
import java.math.RoundingMode;
import java.text.DecimalFormat;
import java.text.DecimalFormatSymbols;
import java.util.Currency;
import java.util.Locale;

/**
 * Formats amounts and figures for flag text in the Danish style the readers expect: {@code .} groups thousands and
 * {@code ,} separates decimals, so {@code 175050} DKK reads {@code 1.750,50 DKK}.
 */
final class Amounts {
    private Amounts() {
    }

    static String format(long amountMinor, String currency) {
        int digits = fractionDigits(currency);
        return danish(BigDecimal.valueOf(amountMinor).movePointLeft(digits), digits) + " " + currency;
    }

    /** Rounds to whole major units, for averages where øre would suggest false precision. */
    static String formatWhole(BigDecimal amountMinor, String currency) {
        return danish(amountMinor.movePointLeft(fractionDigits(currency)).setScale(0, RoundingMode.HALF_UP), 0)
                + " " + currency;
    }

    /** One decimal, for example {@code 52,9%}. */
    static String percent(double value) {
        return danish(BigDecimal.valueOf(value).setScale(1, RoundingMode.HALF_UP), 1) + "%";
    }

    /** A ratio, for example {@code 3,4 times}. */
    static String times(double value) {
        return danish(BigDecimal.valueOf(value).setScale(1, RoundingMode.HALF_UP), 1) + " times";
    }

    /** A threshold: whole when it is whole, otherwise one decimal. */
    static String number(double value) {
        return value == Math.rint(value)
                ? danish(BigDecimal.valueOf((long) value), 0)
                : danish(BigDecimal.valueOf(value).setScale(1, RoundingMode.HALF_UP), 1);
    }

    static String plural(long count, String singular, String plural) {
        return count + " " + (count == 1 ? singular : plural);
    }

    private static String danish(BigDecimal value, int fractionDigits) {
        var symbols = new DecimalFormatSymbols(Locale.ROOT);
        symbols.setGroupingSeparator('.');
        symbols.setDecimalSeparator(',');
        var format = new DecimalFormat(fractionDigits == 0 ? "#,##0" : "#,##0." + "0".repeat(fractionDigits), symbols);
        return format.format(value);
    }

    private static int fractionDigits(String currency) {
        try {
            return Math.max(Currency.getInstance(currency).getDefaultFractionDigits(), 0);
        } catch (IllegalArgumentException e) {
            return 2;
        }
    }
}
