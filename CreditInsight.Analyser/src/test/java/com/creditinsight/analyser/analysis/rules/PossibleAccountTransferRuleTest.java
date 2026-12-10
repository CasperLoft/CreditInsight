package com.creditinsight.analyser.analysis.rules;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import org.junit.jupiter.api.Test;

class PossibleAccountTransferRuleTest {
    private final AnalysisRule rule = new PossibleAccountTransferRule();

    @Test
    void flagsMatchingTransactionsOnceAndPreservesIdsAndOrder() {
        CategorizedTransaction first = transaction("tx-1",
                List.of("Overførsel, konto nr. 12345678", "OVERFØRSEL, KONTO NR. 87654321"));
        CategorizedTransaction second = transaction("tx-3", List.of("OVERFØRSEL, KONTO NR. 12345678"));

        List<AnalysisFlag> flags = rule.evaluate(List.of(first,
                transaction("tx-2", List.of("Køb i supermarked")), second));

        assertThat(flags).hasSize(2);
        assertThat(flags.get(0).code()).isEqualTo("POSSIBLE_ACCOUNT_TRANSFER");
        assertThat(flags.get(0).explanation()).contains("possible account transfer");
        assertThat(flags.get(0).reason()).contains("overførsel, konto nr");
        assertThat(flags.get(0).severity()).isEqualTo(FlagSeverity.MEDIUM);
        assertThat(flags.get(0).transactionIds()).containsExactly("tx-1");
        assertThat(flags.get(1).transactionIds()).containsExactly("tx-3");
    }

    @Test
    void returnsNoFlagsForNonMatchesOrEmptyInput() {
        assertThat(rule.evaluate(List.of())).isEmpty();
        assertThat(rule.evaluate(List.of(
                transaction("1", List.of()),
                transaction("2", List.of("Overførsel til ven")),
                transaction("3", List.of("Køb i supermarked"))))).isEmpty();
    }

    private static CategorizedTransaction transaction(String id, List<String> descriptions) {
        return new CategorizedTransaction(new Transaction(id, "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, null, descriptions), Category.UNKNOWN);
    }
}
