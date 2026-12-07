package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.AnalysisPeriod;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.time.LocalDate;
import java.util.List;
import org.junit.jupiter.api.Test;

class AnalysisPeriodsTest {
    private static final LocalDate SEP_1 = LocalDate.of(2026, 9, 1);
    private static final LocalDate OCT_15 = LocalDate.of(2026, 10, 15);
    private static final LocalDate NOV_30 = LocalDate.of(2026, 11, 30);

    @Test
    void coversTheEarliestToTheLatestBookingDateRegardlessOfOrder() {
        var period = AnalysisPeriods.covering(List.of(
                transaction(OCT_15, null, null),
                transaction(NOV_30, null, null),
                transaction(SEP_1, null, null)));

        assertThat(period).contains(new AnalysisPeriod(SEP_1, NOV_30));
    }

    @Test
    void prefersTheBookingDateOverTheOtherDates() {
        var period = AnalysisPeriods.covering(List.of(transaction(OCT_15, SEP_1, NOV_30)));

        assertThat(period).contains(new AnalysisPeriod(OCT_15, OCT_15));
    }

    @Test
    void fallsBackToTheTransactionDateThenTheValueDate() {
        var period = AnalysisPeriods.covering(List.of(
                transaction(null, SEP_1, NOV_30),
                transaction(null, null, NOV_30)));

        assertThat(period).contains(new AnalysisPeriod(SEP_1, NOV_30));
    }

    @Test
    void leavesUndatedTransactionsOut() {
        var period = AnalysisPeriods.covering(List.of(
                transaction(null, null, null),
                transaction(OCT_15, null, null)));

        assertThat(period).contains(new AnalysisPeriod(OCT_15, OCT_15));
    }

    @Test
    void isEmptyWhenNoTransactionHasADate() {
        assertThat(AnalysisPeriods.covering(List.of(transaction(null, null, null)))).isEmpty();
        assertThat(AnalysisPeriods.covering(List.of())).isEmpty();
    }

    private static Transaction transaction(LocalDate booking, LocalDate transactionDate, LocalDate value) {
        return new Transaction("tx", "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                booking, transactionDate, value, null, List.of(), null);
    }
}
