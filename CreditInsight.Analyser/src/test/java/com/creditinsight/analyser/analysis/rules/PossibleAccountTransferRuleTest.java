package com.creditinsight.analyser.analysis.rules;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionReference;
import java.math.BigDecimal;
import java.util.List;
import org.junit.jupiter.api.Test;

class PossibleAccountTransferRuleTest {
    private final AnalysisRule rule = new PossibleAccountTransferRule();

    @Test
    void flagsMatchingTransactionsOnceAndPreservesReferencesAndOrder() {
        Transaction first = transaction("account-a", "ref-1", 0, 1,
                List.of("Overførsel, konto nr. 12345678", "OVERFØRSEL, KONTO NR. 87654321"));
        Transaction fallback = transaction("account-b", null, 2, 3,
                List.of("OVERFØRSEL, KONTO NR. 12345678"));

        List<AnalysisFlag> flags = rule.evaluate(List.of(first,
                transaction("account-a", "other", 0, 2, List.of("Køb i supermarked")), fallback));

        assertThat(flags).hasSize(2);
        assertThat(flags.get(0).code()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
        assertThat(flags.get(0).explanation()).contains("possible account transfer");
        assertThat(flags.get(0).reason()).contains("overførsel, konto nr");
        assertThat(flags.get(0).transactionReference()).isEqualTo(new TransactionReference("account-a", "ref-1", 0, 1));
        assertThat(flags.get(1).transactionReference()).isEqualTo(new TransactionReference("account-b", null, 2, 3));
    }

    @Test
    void returnsNoFlagsForNonMatchesOrEmptyInput() {
        assertThat(rule.evaluate(List.of())).isEmpty();
        assertThat(rule.evaluate(List.of(
                transaction("a", "1", 0, 0, List.of()),
                transaction("a", "2", 0, 1, List.of("Overførsel til ven")),
                transaction("a", "3", 0, 2, List.of("Køb i supermarked"))))).isEmpty();
    }

    private static Transaction transaction(String account, String reference, int page, int index, List<String> descriptions) {
        return new Transaction(account, reference, page, index, BigDecimal.ONE, "DKK", "DBIT",
                null, null, null, descriptions);
    }
}
