package com.creditinsight.analyser.analysis.rules;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.time.LocalDate;
import java.util.ArrayList;
import java.util.List;
import java.util.stream.Stream;
import org.junit.jupiter.api.Test;

/**
 * Covers NEGATIVE_DISPOSABLE, HIGH_FIXED_COST_RATIO and SPENDING_EXCEEDS_INCOME together, since at most one of them is
 * raised per currency. Periods are 2026-09-02 to 2026-11-30, 90 days: about 2.96 months.
 */
class BudgetRulesTest {
    private static final LocalDate START = LocalDate.of(2026, 9, 2);
    private final List<CategorizedTransaction> transactions = new ArrayList<>();
    private int nextId;

    @Test
    void comfortableBudgetRaisesNothing() {
        months(3_000_000, 900_000, 1_000_000);

        assertThat(flags()).isEmpty();
    }

    @Test
    void overspendingOnVariableCostsRaisesSpendingExceedsIncomeOnly() {
        months(3_000_000, 1_200_000, 2_000_000);

        AnalysisFlag flag = single();

        assertThat(flag.code()).isEqualTo("SPENDING_EXCEEDS_INCOME");
        assertThat(flag.severity()).isEqualTo(FlagSeverity.MEDIUM);
        assertThat(flag.transactionIds()).isEmpty();
        // Three months in 90 days: each monthly amount × 3 × 30.4375 / 90, so 30,000 DKK of salary is 30,438 DKK.
        assertThat(flag.explanation()).isEqualTo("Spending is higher than income by about 2.029 DKK a month.\n"
                + "Income about 30.438 DKK, fixed costs 12.175 DKK and other spending 20.292 DKK, all a month.");
        assertThat(flag.reason()).contains("(DKK)").contains("Transfers between own accounts");
    }

    @Test
    void highFixedCostsRaiseTheRatioFlagWithTheFixedCostTransactions() {
        List<String> fixed = months(3_000_000, 1_650_000, 500_000);

        AnalysisFlag flag = single();

        assertThat(flag.code()).isEqualTo("HIGH_FIXED_COST_RATIO");
        assertThat(flag.severity()).isEqualTo(FlagSeverity.MEDIUM);
        assertThat(flag.transactionIds()).containsExactlyElementsOf(fixed);
        assertThat(flag.explanation()).startsWith("Fixed costs such as rent, utilities and insurance take 55,0% of income:");
        assertThat(flag.reason()).contains("more than 50% of income: 55,0% (DKK)");
    }

    @Test
    void fixedCostsAtTheThresholdDoNotRaiseTheRatioFlag() {
        months(3_000_000, 1_500_000, 500_000);

        assertThat(flags()).isEmpty();
    }

    @Test
    void fixedCostsAboveIncomeRaiseOnlyNegativeDisposable() {
        List<String> fixed = months(1_000_000, 1_200_000, 500_000);

        AnalysisFlag flag = single();

        assertThat(flag.code()).isEqualTo("NEGATIVE_DISPOSABLE");
        assertThat(flag.severity()).isEqualTo(FlagSeverity.HIGH);
        assertThat(flag.transactionIds()).containsExactlyElementsOf(fixed);
        assertThat(flag.explanation()).contains("a shortfall of about 2.029 DKK a month before any other spending");
    }

    @Test
    void raisesNothingWithoutCategorizedIncome() {
        // A salary the categorizer missed must not turn every budget negative.
        add(Category.UNKNOWN, TransactionDirection.CREDIT, 3_000_000, 29);
        add(Category.HOUSING_RENT, TransactionDirection.DEBIT, 900_000, 0);
        add(Category.GROCERIES, TransactionDirection.DEBIT, 3_000_000, 10);

        assertThat(flags()).isEmpty();
    }

    @Test
    void lowersTheSeverityWhenIncomeMayBeIncomplete() {
        // A pension of 3,000 DKK a month the categorizer missed: 10% of the recognized salary.
        List<String> fixed = months(3_000_000, 3_600_000, 500_000);
        for (int month = 0; month < 3; month++) {
            add(Category.UNKNOWN, TransactionDirection.CREDIT, 300_000, month * 30 + 15);
        }

        AnalysisFlag flag = single();

        assertThat(flag.code()).isEqualTo("NEGATIVE_DISPOSABLE");
        assertThat(flag.severity()).isEqualTo(FlagSeverity.LOW);
        assertThat(flag.transactionIds()).containsExactlyElementsOf(fixed);
        assertThat(flag.explanation()).endsWith(
                "\nIncome may be incomplete: another 3.044 DKK a month came in that was not recognized as income, "
                        + "such as a pension or a second salary.");
        assertThat(flag.reason()).endsWith("\nRated low instead of high because income may be incomplete: money coming in "
                + "that was not recognized as income is 10,0% of income (10% or more).");
    }

    @Test
    void keepsTheSeverityWhenFewCreditsAreUnrecognized() {
        months(3_000_000, 1_200_000, 2_000_000);
        add(Category.UNKNOWN, TransactionDirection.CREDIT, 800_000, 40);

        AnalysisFlag flag = single();

        assertThat(flag.code()).isEqualTo("SPENDING_EXCEEDS_INCOME");
        assertThat(flag.severity()).isEqualTo(FlagSeverity.MEDIUM);
        assertThat(flag.explanation()).doesNotContain("incomplete");
    }

    @Test
    void givesTotalsOverThePeriodWithoutDates() {
        transactions.add(new CategorizedTransaction(new Transaction("in", "a", null, 1_000_000, "DKK",
                TransactionDirection.CREDIT, null, null, null, null, List.of()), Category.INCOME_SALARY));
        transactions.add(new CategorizedTransaction(new Transaction("out", "a", null, 1_500_000, "DKK",
                TransactionDirection.DEBIT, null, null, null, null, List.of()), Category.SHOPPING));

        assertThat(single().explanation()).startsWith("Spending is higher than income by about 5.000 DKK over the period.");
    }

    private List<AnalysisFlag> flags() {
        return Stream.of(new NegativeDisposableRule(BudgetThresholds.PROVISIONAL),
                        new HighFixedCostRatioRule(BudgetThresholds.PROVISIONAL),
                        new SpendingExceedsIncomeRule(BudgetThresholds.PROVISIONAL))
                .flatMap(rule -> rule.evaluate(transactions).stream()).toList();
    }

    private AnalysisFlag single() {
        List<AnalysisFlag> flags = flags();
        assertThat(flags).hasSize(1);
        return flags.get(0);
    }

    /** Three months of salary, rent and variable spending, on days 0-89. Returns the rent transaction IDs. */
    private List<String> months(long income, long fixed, long variable) {
        List<String> rent = new ArrayList<>();
        for (int month = 0; month < 3; month++) {
            rent.add(add(Category.HOUSING_RENT, TransactionDirection.DEBIT, fixed, month * 30));
            add(Category.GROCERIES, TransactionDirection.DEBIT, variable, month * 30 + 10);
            add(Category.INCOME_SALARY, TransactionDirection.CREDIT, income, month * 30 + 29);
        }
        return rent;
    }

    private String add(Category category, TransactionDirection direction, long amountMinor, int day) {
        String id = "tx-" + nextId++;
        transactions.add(new CategorizedTransaction(new Transaction(id, "a", null, amountMinor, "DKK", direction,
                START.plusDays(day), null, null, null, List.of()), category));
        return id;
    }
}
