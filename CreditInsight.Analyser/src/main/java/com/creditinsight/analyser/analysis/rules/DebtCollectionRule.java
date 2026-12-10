package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import java.math.BigDecimal;
import java.util.Currency;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;
import java.util.stream.Collectors;

/**
 * Raises one {@code DEBT_COLLECTION} flag, severity high, when any transaction is categorized {@code DEBT_COLLECTION}
 * (payments to inkasso agencies and Gældsstyrelsen). The flag lists every such transaction. The rule reads the
 * category only, so {@code UNKNOWN} never triggers it, whatever the bank text says.
 */
public final class DebtCollectionRule implements AnalysisRule {
    static final String CODE = "DEBT_COLLECTION";

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        List<CategorizedTransaction> matches = transactions.stream()
                .filter(t -> t.category() == Category.DEBT_COLLECTION)
                .toList();
        if (matches.isEmpty()) {
            return List.of();
        }
        return List.of(new AnalysisFlag(CODE, explain(matches),
                "Rule DEBT_COLLECTION: raised by any transaction categorized DEBT_COLLECTION.",
                FlagSeverity.HIGH,
                matches.stream().map(CategorizedTransaction::transactionId).toList()));
    }

    private static String explain(List<CategorizedTransaction> matches) {
        // Sum per currency, never across currencies; Math.addExact fails loudly instead of wrapping.
        Map<String, Long> totals = matches.stream().collect(Collectors.toMap(
                t -> t.transaction().currency(), t -> t.transaction().amountMinor(), Math::addExact, TreeMap::new));
        String amounts = totals.entrySet().stream()
                .map(e -> format(e.getValue(), e.getKey()))
                .collect(Collectors.joining(", "));
        return "%d transaction%s with debt collection (inkasso or Gældsstyrelsen) in the period, totalling %s."
                .formatted(matches.size(), matches.size() == 1 ? "" : "s", amounts);
    }

    private static String format(long amountMinor, String currency) {
        int digits;
        try {
            digits = Math.max(Currency.getInstance(currency).getDefaultFractionDigits(), 0);
        } catch (IllegalArgumentException e) {
            digits = 2;
        }
        return BigDecimal.valueOf(amountMinor).movePointLeft(digits).toPlainString() + " " + currency;
    }
}
