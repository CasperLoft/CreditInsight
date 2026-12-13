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
import org.junit.jupiter.api.Test;

/**
 * Periods are 90 days, 2026-09-05 to 2026-12-03, held open by an UNKNOWN transaction on each end. The first third is
 * days 0-29, the last third days 60-89. Salary is 25,000 DKK a month unless a test says otherwise.
 */
class GamblingRuleTest {
    private static final LocalDate START = LocalDate.of(2026, 9, 5);
    private final AnalysisRule rule = new GamblingRule(GamblingThresholds.PROVISIONAL, BudgetThresholds.PROVISIONAL);
    private final List<CategorizedTransaction> transactions = new ArrayList<>();
    private int nextId;

    @Test
    void raisesNothingWithoutGamblingStakes() {
        salary();
        add(Category.GAMBLING_WINNINGS, TransactionDirection.CREDIT, 50_000, "DKK", 10);

        assertThat(rule.evaluate(transactions)).isEmpty();
        assertThat(rule.evaluate(List.of())).isEmpty();
    }

    @Test
    void recreationalGamblingIsLowAndListsStakesAndWinnings() {
        salary();
        String first = add(Category.GAMBLING, TransactionDirection.DEBIT, 10_000, "DKK", 5);
        String won = add(Category.GAMBLING_WINNINGS, TransactionDirection.CREDIT, 5_000, "DKK", 6);
        String second = add(Category.GAMBLING, TransactionDirection.DEBIT, 20_000, "DKK", 40);

        AnalysisFlag flag = single();

        assertThat(flag.code()).isEqualTo("GAMBLING");
        assertThat(flag.severity()).isEqualTo(FlagSeverity.LOW);
        assertThat(flag.transactionIds()).containsExactly(first, won, second);
        // 300 DKK over 90 days is 101 DKK a month; 300 of 75,000 DKK income is 0.4%.
        assertThat(flag.explanation())
                .contains("Spends about 101 DKK a month on gambling, which is 0,4% of income.")
                .contains("on 2 different days")
                .contains("Lost 250 DKK overall");
        assertThat(flag.reason()).contains("below the levels for a medium rating");
    }

    @Test
    void shareOfIncomeAboveTheMediumThresholdIsMedium() {
        salary();
        // 4,500 DKK of 75,000 DKK is 6%, all in the middle third, so there is no trend.
        for (int day = 35; day < 38; day++) {
            add(Category.GAMBLING, TransactionDirection.DEBIT, 150_000, "DKK", day);
        }

        AnalysisFlag flag = single();

        assertThat(flag.severity()).isEqualTo(FlagSeverity.MEDIUM);
        assertThat(flag.reason()).contains("5% or more of income goes to gambling: 6,0% (DKK).");
    }

    @Test
    void frequentSmallBetsAreMediumByGamblingDays() {
        salary();
        // 18 days spread evenly over 90 days is 6.1 days a month; 1,800 DKK is 2.4% of income.
        for (int day = 2; day < 90; day += 5) {
            add(Category.GAMBLING, TransactionDirection.DEBIT, 10_000, "DKK", day);
        }

        AnalysisFlag flag = single();

        assertThat(flag.severity()).isEqualTo(FlagSeverity.MEDIUM);
        assertThat(flag.reason()).contains("Gambles on 5 or more days a month: 6,1 days on average.");
    }

    @Test
    void highShareOfIncomeIsHigh() {
        salary();
        add(Category.GAMBLING, TransactionDirection.DEBIT, 1_200_000, "DKK", 45);

        AnalysisFlag flag = single();

        assertThat(flag.severity()).isEqualTo(FlagSeverity.HIGH);
        assertThat(flag.reason()).contains("15% or more of income goes to gambling: 16,0% (DKK).");
    }

    @Test
    void repeatedDepositsOnTheSameDayAreHighEvenWithoutCategorizedIncome() {
        add(Category.UNKNOWN, TransactionDirection.CREDIT, 10_000_000, "DKK", 1);
        for (int day : new int[] {40, 41, 42}) {
            for (int i = 0; i < 3; i++) {
                add(Category.GAMBLING, TransactionDirection.DEBIT, 5_000, "DKK", day);
            }
        }

        AnalysisFlag flag = single();

        assertThat(flag.severity()).isEqualTo(FlagSeverity.HIGH);
        // An UNKNOWN credit is never income, so the share is not available.
        assertThat(flag.explanation()).contains("No income was recognized, so the share of income is unknown.")
                .contains("On 3 days there were 3 or more gambling deposits on the same day.");
        assertThat(flag.reason()).contains("3 or more days with 3 or more deposits on the same day: 3 days.");
    }

    @Test
    void risingSpendingRaisesMediumToHighButNotLow() {
        salary();
        add(Category.GAMBLING, TransactionDirection.DEBIT, 10_000, "DKK", 70);
        AnalysisFlag low = single();
        assertThat(low.severity()).isEqualTo(FlagSeverity.LOW);
        assertThat(low.explanation()).contains("Gambling (DKK) started after the first third of the period.");

        // 1,000 DKK in the first third, 4,000 DKK in the last: 6.7% of income and a 4x trend.
        add(Category.GAMBLING, TransactionDirection.DEBIT, 100_000, "DKK", 10);
        add(Category.GAMBLING, TransactionDirection.DEBIT, 390_000, "DKK", 80);
        AnalysisFlag high = single();

        assertThat(high.severity()).isEqualTo(FlagSeverity.HIGH);
        assertThat(high.explanation()).contains("Gambling (DKK) in the last third of the period was 4,0 times the first third.");
        assertThat(high.reason()).contains("was 2 times the first third or more: 4,0 times (DKK).");
    }

    @Test
    void comparesEachCurrencyWithIncomeInTheSameCurrency() {
        salary();
        add(Category.INCOME_SALARY, TransactionDirection.CREDIT, 1_000_000, "SEK", 20);
        add(Category.GAMBLING, TransactionDirection.DEBIT, 10_000, "DKK", 45);
        add(Category.GAMBLING, TransactionDirection.DEBIT, 200_000, "SEK", 46);

        AnalysisFlag flag = single();

        assertThat(flag.severity()).isEqualTo(FlagSeverity.HIGH);
        assertThat(flag.explanation()).contains("which is 0,1% of income.").contains("which is 20,0% of income.")
                .contains("Staked 100 DKK in total. No winnings were identified")
                .contains("Staked 2.000 SEK in total. No winnings were identified");
        assertThat(flag.reason()).contains("15% or more of income goes to gambling: 20,0% (SEK).").doesNotContain("(DKK)");
    }

    @Test
    void theShareOfIncomeDoesNotRaiseTheSeverityWhenIncomeMayBeIncomplete() {
        salary();
        add(Category.UNKNOWN, TransactionDirection.CREDIT, 1_000_000, "DKK", 50);
        add(Category.GAMBLING, TransactionDirection.DEBIT, 1_500_000, "DKK", 45);

        AnalysisFlag flag = single();

        // 15,000 of 75,000 DKK recognized income is 20%, High on its own; 10,000 DKK more came in unrecognized.
        assertThat(flag.severity()).isEqualTo(FlagSeverity.LOW);
        assertThat(flag.explanation()).contains("which is 20,0% of recognized income.");
        assertThat(flag.reason()).contains("Share of income not used for the rating (DKK)");
    }

    @Test
    void aPeriodShorterThanAMonthCountsAsAMonth() {
        // One bet in a 3-day period would extrapolate to 10.1 days a month; counted as a month it is 1.
        transactions.add(transaction("first", Category.UNKNOWN, TransactionDirection.DEBIT, 100, "DKK", 0));
        add(Category.GAMBLING, TransactionDirection.DEBIT, 10_000, "DKK", 1);
        transactions.add(transaction("last", Category.UNKNOWN, TransactionDirection.DEBIT, 100, "DKK", 2));

        List<AnalysisFlag> flags = rule.evaluate(transactions);

        assertThat(flags).singleElement().satisfies(flag -> {
            assertThat(flag.severity()).isEqualTo(FlagSeverity.LOW);
            assertThat(flag.reason()).doesNotContain("Gambles on");
        });
    }

    private AnalysisFlag single() {
        List<AnalysisFlag> flags = rule.evaluate(withPeriodAnchors());
        assertThat(flags).hasSize(1);
        return flags.get(0);
    }

    private List<CategorizedTransaction> withPeriodAnchors() {
        var all = new ArrayList<>(transactions);
        all.add(transaction("start", Category.UNKNOWN, TransactionDirection.DEBIT, 100, "DKK", 0));
        all.add(transaction("end", Category.UNKNOWN, TransactionDirection.DEBIT, 100, "DKK", 89));
        return all;
    }

    private void salary() {
        for (int day : new int[] {25, 55, 85}) {
            add(Category.INCOME_SALARY, TransactionDirection.CREDIT, 2_500_000, "DKK", day);
        }
    }

    private String add(Category category, TransactionDirection direction, long amountMinor, String currency, int day) {
        String id = "tx-" + nextId++;
        transactions.add(transaction(id, category, direction, amountMinor, currency, day));
        return id;
    }

    private static CategorizedTransaction transaction(String id, Category category, TransactionDirection direction,
                                                      long amountMinor, String currency, int day) {
        return new CategorizedTransaction(new Transaction(id, "account-a", null, amountMinor, currency, direction,
                START.plusDays(day), null, null, "Operator " + (day % 2), List.of()), category);
    }
}
