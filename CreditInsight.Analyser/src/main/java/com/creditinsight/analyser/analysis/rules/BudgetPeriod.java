package com.creditinsight.analyser.analysis.rules;

import com.creditinsight.analyser.analysis.AnalysisPeriods;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import java.math.BigDecimal;
import java.math.MathContext;
import java.time.temporal.ChronoUnit;
import java.util.List;

/**
 * Expresses period totals as monthly averages for explanations: total × 30.4375 ÷ days in the period. Without dated
 * transactions there is no period, and amounts are given as totals over the period instead.
 */
final class BudgetPeriod {
    private static final BigDecimal DAYS_PER_MONTH = new BigDecimal("30.4375");

    private final long days;

    private BudgetPeriod(long days) {
        this.days = days;
    }

    static BudgetPeriod of(List<CategorizedTransaction> transactions) {
        return new BudgetPeriod(AnalysisPeriods.covering(
                        transactions.stream().map(CategorizedTransaction::transaction).toList())
                .map(p -> ChronoUnit.DAYS.between(p.start(), p.end()) + 1).orElse(0L));
    }

    /** For example {@code 30000 DKK}, rounded to whole units; per month when there is a period. */
    String amount(long totalMinor, String currency) {
        BigDecimal value = days == 0 ? BigDecimal.valueOf(totalMinor)
                : BigDecimal.valueOf(totalMinor).multiply(DAYS_PER_MONTH)
                        .divide(BigDecimal.valueOf(days), MathContext.DECIMAL64);
        return Amounts.formatWhole(value, currency);
    }

    /** {@code per month} or {@code over the period}. */
    String unit() {
        return days == 0 ? "over the period" : "per month";
    }
}
