package com.creditinsight.analyser.analysis.rules;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.AnalysisFlag;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.FlagSeverity;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.ArrayList;
import java.util.List;
import org.junit.jupiter.api.Test;

class PenaltyFeesRuleTest {
    private final List<CategorizedTransaction> transactions = new ArrayList<>();
    private final PenaltyFeesRule rule = new PenaltyFeesRule(PenaltyFeeThresholds.PROVISIONAL);
    private int nextId;

    @Test
    void threeFeesRaiseAMediumFlagListingEveryFee() {
        String first = add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");
        add(Category.GROCERIES, TransactionDirection.DEBIT, 50_000, "DKK");
        String second = add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");
        String third = add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 19_586, "DKK");

        assertThat(rule.evaluate(transactions)).singleElement().satisfies(flag -> {
            assertThat(flag.code()).isEqualTo("PENALTY_FEES");
            assertThat(flag.severity()).isEqualTo(FlagSeverity.MEDIUM);
            assertThat(flag.transactionIds()).containsExactly(first, second, third);
            assertThat(flag.explanation()).isEqualTo("3 penalty fees in the period (reminder fees, overdraft "
                    + "interest, late-payment interest or returned payments), totalling 395.86 DKK.");
            assertThat(flag.reason()).isEqualTo(
                    "Rule PENALTY_FEES: 3 transactions categorized PENALTY_FEES ≥ 3. Threshold is provisional.");
        });
    }

    @Test
    void twoFeesRaiseNothing() {
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");

        assertThat(rule.evaluate(transactions)).isEmpty();
    }

    @Test
    void refundedFeesDoNotCount() {
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");
        add(Category.PENALTY_FEES, TransactionDirection.CREDIT, 10_000, "DKK");

        assertThat(rule.evaluate(transactions)).isEmpty();
    }

    @Test
    void countsAcrossCurrenciesButTotalsEachOnItsOwn() {
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 1_500, "EUR");
        add(Category.PENALTY_FEES, TransactionDirection.DEBIT, 10_000, "DKK");

        assertThat(rule.evaluate(transactions)).extracting(AnalysisFlag::explanation).singleElement().asString()
                .endsWith("totalling 200.00 DKK, 15.00 EUR.");
    }

    private String add(Category category, TransactionDirection direction, long amountMinor, String currency) {
        String id = "tx-" + nextId++;
        transactions.add(new CategorizedTransaction(new Transaction(id, "a", null, amountMinor, currency, direction,
                null, null, null, null, List.of()), category));
        return id;
    }
}
