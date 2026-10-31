package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;
import static org.assertj.core.api.Assertions.assertThatThrownBy;

import com.creditinsight.analyser.analysis.model.AnalysisResult;
import com.creditinsight.analyser.analysis.model.TransactionReference;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
import com.creditinsight.analyser.input.EnableBankingTransactionParser;
import com.creditinsight.analyser.input.TransactionParsingException;
import java.nio.charset.StandardCharsets;
import java.util.List;
import org.junit.jupiter.api.Test;

class AnalysisCoordinatorTest {
    private final AnalysisCoordinator coordinator = new AnalysisCoordinator(
            new EnableBankingTransactionParser(), List.of(new PossibleAccountTransferRule()));

    @Test
    void parsesPayloadAndReturnsFlagsAssociatedWithInput() throws Exception {
        String payload;
        try (var fixture = getClass().getResourceAsStream("/synthetic-transactions.json")) {
            payload = new String(fixture.readAllBytes(), StandardCharsets.UTF_8);
        }

        AnalysisResult result = coordinator.analyse("analysis-1", payload);

        assertThat(result.analysisId()).isEqualTo("analysis-1");
        assertThat(result.flags()).hasSize(1);
        assertThat(result.flags().get(0).code()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
        assertThat(result.flags().get(0).transactionReference())
                .isEqualTo(new TransactionReference("account-a", "ref-1", 0, 0));
    }

    @Test
    void returnsEmptyFlagsForInputWithoutMatches() {
        AnalysisResult result = coordinator.analyse("analysis-2", """
                {"accounts":[{"accountId":"a","rawProviderResponsePages":[{"transactions":[]}]}]}
                """);
        assertThat(result.flags()).isEmpty();
    }

    @Test
    void rejectsInvalidInputInsteadOfReturningAnEmptyResult() {
        assertThatThrownBy(() -> coordinator.analyse(" ", "{}"))
                .isInstanceOf(IllegalArgumentException.class);
        assertThatThrownBy(() -> coordinator.analyse("analysis-1", "invalid"))
                .isInstanceOf(TransactionParsingException.class);
    }
}
