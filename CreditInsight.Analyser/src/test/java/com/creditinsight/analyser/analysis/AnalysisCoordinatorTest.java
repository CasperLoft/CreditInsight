package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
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
    }

    @Test
    void returnsEmptyFlagsForInputWithoutMatches() {
        assertThat(coordinator.analyse("analysis-2", List.of()).flags()).isEmpty();
    }

    @Test
    void rejectsBlankAnalysisId() {
        assertThatThrownBy(() -> coordinator.analyse(" ", List.of())).isInstanceOf(IllegalArgumentException.class);
    }

    private static Transaction transaction(String id, List<String> remittance) {
        return new Transaction(id, "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, null, remittance);
    }
}
