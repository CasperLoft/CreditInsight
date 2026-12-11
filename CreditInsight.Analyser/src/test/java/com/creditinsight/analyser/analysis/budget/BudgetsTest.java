package com.creditinsight.analyser.analysis.budget;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.CurrencyBudget;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import org.junit.jupiter.api.Test;

class BudgetsTest {
    @Test
    void countsCreditsOnlyInIncomeCategoriesAndDebitsByTheirRole() {
        List<CurrencyBudget> budgets = Budgets.calculate(List.of(
                credit(Category.INCOME_SALARY, 3_000_000),
                credit(Category.UNKNOWN, 50_000),
                credit(Category.GAMBLING_WINNINGS, 20_000),
                credit(Category.TRANSFER_OWN_ACCOUNT, 200_000),
                debit(Category.HOUSING_RENT, 1_000_000),
                debit(Category.UTILITIES, 50_000),
                debit(Category.GROCERIES, 300_000),
                debit(Category.UNKNOWN, 100_000),
                debit(Category.GAMBLING, 40_000),
                debit(Category.TRANSFER_OWN_ACCOUNT, 200_000)));

        assertThat(budgets).containsExactly(new CurrencyBudget("DKK", 3_000_000, 1_050_000, 440_000, 50_000));
        assertThat(budgets.get(0).disposableMinor()).isEqualTo(1_950_000);
        assertThat(budgets.get(0).remainingMinor()).isEqualTo(1_510_000);
    }

    @Test
    void keepsCurrenciesApartAndOrdersThem() {
        var sek = new Transaction("tx-sek", "a", null, 700, "SEK", TransactionDirection.DEBIT,
                null, null, null, null, List.of());

        assertThat(Budgets.calculate(List.of(new CategorizedTransaction(sek, Category.GROCERIES),
                credit(Category.INCOME_SALARY, 100))))
                .containsExactly(new CurrencyBudget("DKK", 100, 0, 0, 0), new CurrencyBudget("SEK", 0, 0, 700, 0));
        assertThat(Budgets.calculate(List.of())).isEmpty();
    }

    @Test
    void failsInsteadOfOverflowing() {
        assertThatThrownBy(() -> Budgets.calculate(List.of(
                credit(Category.INCOME_SALARY, Long.MAX_VALUE), credit(Category.INCOME_OTHER, 1))))
                .isInstanceOf(ArithmeticException.class);
    }

    private static CategorizedTransaction credit(Category category, long amountMinor) {
        return of(TransactionDirection.CREDIT, category, amountMinor);
    }

    private static CategorizedTransaction debit(Category category, long amountMinor) {
        return of(TransactionDirection.DEBIT, category, amountMinor);
    }

    private static CategorizedTransaction of(TransactionDirection direction, Category category, long amountMinor) {
        return new CategorizedTransaction(new Transaction("tx", "a", null, amountMinor, "DKK", direction,
                null, null, null, null, List.of()), category);
    }
}
