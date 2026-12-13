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

class DebtCollectionRuleTest {
    private final AnalysisRule rule = new DebtCollectionRule();

    @Test
    void raisesOneHighFlagListingEveryDebtCollectionTransactionInOrder() {
        List<AnalysisFlag> flags = rule.evaluate(List.of(
                transaction("tx-1", Category.DEBT_COLLECTION, 125_000, "DKK"),
                transaction("tx-2", Category.GROCERIES, 30_000, "DKK"),
                transaction("tx-3", Category.DEBT_COLLECTION, 50_050, "DKK")));

        assertThat(flags).singleElement().satisfies(flag -> {
            assertThat(flag.code()).isEqualTo("DEBT_COLLECTION");
            assertThat(flag.severity()).isEqualTo(FlagSeverity.HIGH);
            assertThat(flag.transactionIds()).containsExactly("tx-1", "tx-3");
            assertThat(flag.explanation()).contains("2 transactions").contains("1.750,50 DKK");
            assertThat(flag.reason()).contains("debt collection");
        });
    }

    @Test
    void sumsEachCurrencySeparately() {
        List<AnalysisFlag> flags = rule.evaluate(List.of(
                transaction("tx-1", Category.DEBT_COLLECTION, 10_000, "SEK"),
                transaction("tx-2", Category.DEBT_COLLECTION, 20_000, "DKK")));

        assertThat(flags).singleElement().satisfies(flag -> {
            assertThat(flag.explanation()).contains("200,00 DKK, 100,00 SEK");
        });
        assertThat(rule.evaluate(List.of(transaction("tx-1", Category.DEBT_COLLECTION, 500, "DKK"))).get(0)
                .explanation()).contains("1 transaction with");
    }

    @Test
    void raisesNothingWithoutDebtCollection() {
        assertThat(rule.evaluate(List.of())).isEmpty();
        assertThat(rule.evaluate(List.of(
                transaction("tx-1", Category.LOAN_REPAYMENT, 100, "DKK"),
                transaction("tx-2", Category.PENALTY_FEES, 100, "DKK"),
                transaction("tx-3", Category.HOUSING_RENT, 100, "DKK")))).isEmpty();
    }

    @Test
    void neverTreatsUnknownAsDebtCollectionWhateverTheBankTextSays() {
        var unknown = new CategorizedTransaction(new Transaction("tx-1", "account-a", null, 100, "DKK",
                TransactionDirection.DEBIT, null, null, null, "Inkasso A/S", List.of("Gældsstyrelsen inkasso")),
                Category.UNKNOWN);

        assertThat(rule.evaluate(List.of(unknown))).isEmpty();
    }

    private static CategorizedTransaction transaction(String id, Category category, long amountMinor, String currency) {
        return new CategorizedTransaction(new Transaction(id, "account-a", null, amountMinor, currency,
                TransactionDirection.DEBIT, null, null, null, null, List.of()), category);
    }
}
