package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.Map;
import java.util.Objects;
import java.util.TreeMap;
import java.util.stream.Collectors;

/**
 * Raises one {@code PENALTY_FEES} flag, severity medium, when the period holds {@code penaltyFeeCount} or more debits
 * categorized {@code PENALTY_FEES} (reminder fees, overdraft interest and fees, late-payment interest, returned-payment
 * fees), and lists them. The count spans currencies; the totals in the explanation never do.
 */
public final class PenaltyFeesRule implements AnalysisRule {
    static final String CODE = "PENALTY_FEES";

    private final PenaltyFeeThresholds thresholds;

    public PenaltyFeesRule(PenaltyFeeThresholds thresholds) {
        this.thresholds = Objects.requireNonNull(thresholds, "thresholds");
    }

    @Override
    public List<AnalysisFlag> evaluate(List<CategorizedTransaction> transactions) {
        List<CategorizedTransaction> fees = transactions.stream()
                .filter(t -> t.category() == Category.PENALTY_FEES
                        && t.transaction().direction() == TransactionDirection.DEBIT)
                .toList();
        if (fees.size() < thresholds.penaltyFeeCount()) {
            return List.of();
        }
        return List.of(new AnalysisFlag(CODE, explain(fees),
                "%d or more penalty fees in the period: %d.\nThis threshold is provisional."
                        .formatted(thresholds.penaltyFeeCount(), fees.size()),
                FlagSeverity.MEDIUM,
                fees.stream().map(CategorizedTransaction::transactionId).toList()));
    }

    private static String explain(List<CategorizedTransaction> fees) {
        Map<String, Long> totals = fees.stream().collect(Collectors.toMap(
                t -> t.transaction().currency(), t -> t.transaction().amountMinor(), Math::addExact, TreeMap::new));
        String amounts = totals.entrySet().stream()
                .map(e -> Amounts.format(e.getValue(), e.getKey()))
                .collect(Collectors.joining(", "));
        return ("%s in the period, totalling %s.\n"
                + "Penalty fees are reminder fees, overdraft interest, late-payment interest and returned payments.")
                .formatted(Amounts.plural(fees.size(), "penalty fee", "penalty fees"), amounts);
    }
}
