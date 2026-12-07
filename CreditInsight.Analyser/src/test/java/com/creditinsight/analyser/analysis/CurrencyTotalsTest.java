package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.model.CurrencyTotal;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import org.junit.jupiter.api.Test;

class CurrencyTotalsTest {

    @Test
    void sumsCreditsAsInAndDebitsAsOutAndSubtractsThemPerCurrency() {
        var totals = CurrencyTotals.calculate(List.of(
                transaction("tx-1", 2_500_000, "DKK", TransactionDirection.CREDIT),
                transaction("tx-2", 12_550, "DKK", TransactionDirection.DEBIT),
                transaction("tx-3", 7_450, "DKK", TransactionDirection.DEBIT),
                transaction("tx-4", 1_000, "EUR", TransactionDirection.DEBIT)));

        assertThat(totals).containsExactly(
                new CurrencyTotal("DKK", 2_500_000, 20_000, 2_480_000),
                new CurrencyTotal("EUR", 0, 1_000, -1_000));
    }

    @Test
    void ordersCurrenciesByCodeRegardlessOfInputOrder() {
        var totals = CurrencyTotals.calculate(List.of(
                transaction("tx-1", 1, "SEK", TransactionDirection.CREDIT),
                transaction("tx-2", 1, "DKK", TransactionDirection.CREDIT),
                transaction("tx-3", 1, "EUR", TransactionDirection.CREDIT)));

        assertThat(totals).extracting(CurrencyTotal::currency).containsExactly("DKK", "EUR", "SEK");
    }

    @Test
    void groupsCurrencyCodesCaseInsensitively() {
        var totals = CurrencyTotals.calculate(List.of(
                transaction("tx-1", 100, "dkk", TransactionDirection.CREDIT),
                transaction("tx-2", 50, "DKK", TransactionDirection.DEBIT)));

        assertThat(totals).containsExactly(new CurrencyTotal("DKK", 100, 50, 50));
    }

    @Test
    void discretionaryAmountHandlesTheLargestTotals() {
        var totals = CurrencyTotals.calculate(List.of(
                transaction("tx-1", Long.MAX_VALUE, "DKK", TransactionDirection.DEBIT)));

        assertThat(totals).containsExactly(new CurrencyTotal("DKK", 0, Long.MAX_VALUE, -Long.MAX_VALUE));
    }

    @Test
    void returnsNoTotalsWithoutTransactions() {
        assertThat(CurrencyTotals.calculate(List.of())).isEmpty();
    }

    @Test
    void rejectsTotalsThatDoNotFitInALong() {
        var transactions = List.of(
                transaction("tx-1", Long.MAX_VALUE, "DKK", TransactionDirection.DEBIT),
                transaction("tx-2", 1, "DKK", TransactionDirection.DEBIT));

        assertThatThrownBy(() -> CurrencyTotals.calculate(transactions))
                .isInstanceOf(IllegalArgumentException.class);
    }

    private static Transaction transaction(String id, long amountMinor, String currency, TransactionDirection direction) {
        return new Transaction(id, "account-a", null, amountMinor, currency, direction,
                null, null, null, null, List.of(), null);
    }
}
