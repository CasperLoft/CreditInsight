package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.model.CurrencyTotal;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.TreeMap;

/**
 * Sums credits and debits per currency, and what is left after the debits. Amounts are never converted between currencies, so the result has one entry
 * per currency present, ordered by currency code so the same input always gives the same result.
 */
final class CurrencyTotals {
    private CurrencyTotals() {
    }

    static List<CurrencyTotal> calculate(List<Transaction> transactions) {
        // ISO 4217 codes are upper case; grouping on the upper-case code keeps "dkk" and "DKK" in one total.
        Map<String, long[]> totals = new TreeMap<>();
        for (Transaction transaction : transactions) {
            long[] inAndOut = totals.computeIfAbsent(
                    transaction.currency().toUpperCase(Locale.ROOT), currency -> new long[2]);
            int slot = transaction.direction() == TransactionDirection.CREDIT ? 0 : 1;
            try {
                inAndOut[slot] = Math.addExact(inAndOut[slot], transaction.amountMinor());
            } catch (ArithmeticException e) {
                // A wrapped total would be silently wrong, so the request is rejected instead.
                throw new IllegalArgumentException("currency total exceeds the supported range");
            }
        }
        return totals.entrySet().stream()
                // Both totals are non-negative, so the difference always fits in a long.
                .map(entry -> new CurrencyTotal(entry.getKey(), entry.getValue()[0], entry.getValue()[1],
                        entry.getValue()[0] - entry.getValue()[1]))
                .toList();
    }
}
