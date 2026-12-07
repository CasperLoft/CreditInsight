package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.model.AnalysisPeriod;
import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.CurrencyTotal;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
import java.time.LocalDate;
import java.util.List;
import org.junit.jupiter.api.Test;

class AnalysisCoordinatorTest {
    private final AnalysisCoordinator coordinator = new AnalysisCoordinator(List.of(new PossibleAccountTransferRule()));

    @Test
    void returnsFlagsThatReferenceTransactionIds() {
        AnalysisResult result = coordinator.analyse("analysis-1", List.of(
                transaction("tx-1", List.of("Overførsel, konto nr. 12345678", "Synthetic")),
                transaction("tx-2", List.of("Shop"))));

        assertThat(result.analysisId()).isEqualTo("analysis-1");
        assertThat(result.transactionCount()).isEqualTo(2);
        assertThat(result.flags()).hasSize(1);
        assertThat(result.flags().get(0).code()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
        assertThat(result.flags().get(0).transactionId()).isEqualTo("tx-1");
        assertThat(result.currencyTotals()).containsExactly(new CurrencyTotal("DKK", 0, 200, -200));
    }

    @Test
    void reportsThePeriodCoveredByTheTransactions() {
        var september = booked("tx-1", LocalDate.of(2026, 9, 1));
        var november = booked("tx-2", LocalDate.of(2026, 11, 30));

        AnalysisResult result = coordinator.analyse("analysis-3", List.of(november, september));

        assertThat(result.period()).isEqualTo(new AnalysisPeriod(LocalDate.of(2026, 9, 1), LocalDate.of(2026, 11, 30)));
    }

    @Test
    void reportsNoPeriodWithoutDatedTransactions() {
        assertThat(coordinator.analyse("analysis-4", List.of(transaction("tx-1", List.of()))).period()).isNull();
    }

    @Test
    void returnsEmptyFlagsForInputWithoutMatches() {
        assertThat(coordinator.analyse("analysis-2", List.of()).flags()).isEmpty();
    }

    @Test
    void rejectsBlankAnalysisId() {
        assertThatThrownBy(() -> coordinator.analyse(" ", List.of())).isInstanceOf(IllegalArgumentException.class);
    }

    private static Transaction booked(String id, LocalDate bookingDate) {
        return new Transaction(id, "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                bookingDate, null, null, null, List.of(), null);
    }

    private static Transaction transaction(String id, List<String> remittance) {
        return new Transaction(id, "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, null, remittance, null);
    }
}
