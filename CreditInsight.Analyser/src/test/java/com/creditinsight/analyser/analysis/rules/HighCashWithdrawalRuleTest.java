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

/** Periods are 2026-09-02 to 2026-11-30, 90 days: about 2.96 months. */
class HighCashWithdrawalRuleTest {
    private static final LocalDate START = LocalDate.of(2026, 9, 2);
    private final List<CategorizedTransaction> transactions = new ArrayList<>();
    private final HighCashWithdrawalRule rule = new HighCashWithdrawalRule(CashWithdrawalThresholds.PROVISIONAL);
    private int nextId;

    @Test
    void cashAboveTheShareRaisesALowFlagWithTheWithdrawals() {
        add(Category.HOUSING_RENT, TransactionDirection.DEBIT, 1_500_000, "DKK", 0);
        add(Category.GROCERIES, TransactionDirection.DEBIT, 1_100_000, "DKK", 10);
        String first = add(Category.CASH_WITHDRAWAL, TransactionDirection.DEBIT, 300_000, "DKK", 20);
        String second = add(Category.CASH_WITHDRAWAL, TransactionDirection.DEBIT, 300_000, "DKK", 89);

        List<AnalysisFlag> flags = rule.evaluate(transactions);

        assertThat(flags).singleElement().satisfies(flag -> {
            assertThat(flag.code()).isEqualTo("HIGH_CASH_WITHDRAWAL");
            assertThat(flag.severity()).isEqualTo(FlagSeverity.LOW);
            assertThat(flag.transactionIds()).containsExactly(first, second);
            // 6,000 of 32,000 DKK over 90 days: 18.75%, about 2029 of 10822 DKK a month.
            assertThat(flag.explanation()).isEqualTo(
                    "Cash withdrawals take 18.8% of spending: 2029 DKK of 10822 DKK per month, in 2 withdrawals.");
            assertThat(flag.reason()).isEqualTo("Rule HIGH_CASH_WITHDRAWAL: cash withdrawals 18.8% of spending > 15% "
                    + "(DKK). Threshold is provisional.");
        });
    }

    @Test
    void cashAtTheShareRaisesNothing() {
        add(Category.GROCERIES, TransactionDirection.DEBIT, 850_000, "DKK", 0);
        add(Category.CASH_WITHDRAWAL, TransactionDirection.DEBIT, 150_000, "DKK", 89);

        assertThat(rule.evaluate(transactions)).isEmpty();
    }

    @Test
    void excludedDebitsDoNotCountAsSpending() {
        // Without the transfer, cash is 20% of spending; counting the transfer would bring it down to 2%.
        add(Category.GROCERIES, TransactionDirection.DEBIT, 800_000, "DKK", 0);
        add(Category.TRANSFER_OWN_ACCOUNT, TransactionDirection.DEBIT, 9_000_000, "DKK", 5);
        add(Category.CASH_WITHDRAWAL, TransactionDirection.DEBIT, 200_000, "DKK", 89);

        assertThat(rule.evaluate(transactions)).extracting(AnalysisFlag::explanation)
                .singleElement().asString().startsWith("Cash withdrawals take 20.0% of spending:");
    }

    @Test
    void comparesEachCurrencyOnItsOwn() {
        add(Category.GROCERIES, TransactionDirection.DEBIT, 1_000_000, "DKK", 0);
        add(Category.CASH_WITHDRAWAL, TransactionDirection.DEBIT, 50_000, "DKK", 10);
        add(Category.GROCERIES, TransactionDirection.DEBIT, 10_000, "EUR", 20);
        String euros = add(Category.CASH_WITHDRAWAL, TransactionDirection.DEBIT, 10_000, "EUR", 89);

        assertThat(rule.evaluate(transactions)).singleElement().satisfies(flag -> {
            assertThat(flag.transactionIds()).containsExactly(euros);
            assertThat(flag.reason()).contains("50.0% of spending").contains("(EUR)");
        });
    }

    @Test
    void raisesNothingWithoutCashWithdrawals() {
        add(Category.GROCERIES, TransactionDirection.DEBIT, 1_000_000, "DKK", 0);
        add(Category.UNKNOWN, TransactionDirection.DEBIT, 1_000_000, "DKK", 89);

        assertThat(rule.evaluate(transactions)).isEmpty();
    }

    private String add(Category category, TransactionDirection direction, long amountMinor, String currency, int day) {
        String id = "tx-" + nextId++;
        transactions.add(new CategorizedTransaction(new Transaction(id, "a", null, amountMinor, currency, direction,
                START.plusDays(day), null, null, null, List.of()), category));
        return id;
    }
}
