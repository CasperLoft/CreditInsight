package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.categorization.TransactionCategorizer;
import com.creditinsight.analyser.analysis.categorization.UnknownCategorizer;
import com.creditinsight.analyser.analysis.model.AnalysisPeriod;
import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.CurrencyTotal;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.analyser.analysis.rules.DebtCollectionRule;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
import java.time.LocalDate;
import java.util.List;
import org.junit.jupiter.api.Test;

class AnalysisCoordinatorTest {
    private final AnalysisCoordinator coordinator = new AnalysisCoordinator(new UnknownCategorizer(),
            List.of(new PossibleAccountTransferRule(), new DebtCollectionRule()));

    @Test
    void returnsFlagsThatReferenceTransactionIds() {
        AnalysisResult result = coordinator.analyse("analysis-1", List.of(
                transaction("tx-1", List.of("Overførsel, konto nr. 12345678", "Synthetic")),
                transaction("tx-2", List.of("Shop"))));

        assertThat(result.analysisId()).isEqualTo("analysis-1");
        assertThat(result.transactionCount()).isEqualTo(2);
        assertThat(result.flags()).hasSize(1);
        assertThat(result.flags().get(0).code()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
        assertThat(result.flags().get(0).transactionIds()).containsExactly("tx-1");
        assertThat(result.currencyTotals()).containsExactly(new CurrencyTotal("DKK", 0, 200, -200));
    }

    @Test
    void runsRulesOverTheCategoriesTheCategorizerAssigns() {
        TransactionCategorizer categorizer = txs -> txs.stream().map(t -> new CategorizedTransaction(t,
                t.transactionId().equals("tx-2") ? Category.DEBT_COLLECTION : Category.GROCERIES)).toList();
        var categorizing = new AnalysisCoordinator(categorizer, List.of(new DebtCollectionRule()));

        AnalysisResult result = categorizing.analyse("analysis-5", List.of(
                transaction("tx-1", List.of()), transaction("tx-2", List.of())));

        assertThat(result.flags()).singleElement().satisfies(flag -> {
            assertThat(flag.code()).isEqualTo("DEBT_COLLECTION");
            assertThat(flag.transactionIds()).containsExactly("tx-2");
        });
    }

    @Test
    void rejectsACategorizerThatDropsTransactions() {
        var broken = new AnalysisCoordinator(txs -> List.of(), List.of(new DebtCollectionRule()));

        assertThatThrownBy(() -> broken.analyse("analysis-6", List.of(transaction("tx-1", List.of()))))
                .isInstanceOf(IllegalStateException.class);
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
                bookingDate, null, null, null, List.of());
    }

    private static Transaction transaction(String id, List<String> remittance) {
        return new Transaction(id, "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, null, remittance);
    }
}
