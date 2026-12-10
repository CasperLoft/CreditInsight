package com.creditinsight.analyser.analysis.categorization;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import org.junit.jupiter.api.Test;

class UnknownCategorizerTest {
    @Test
    void categorizesEveryTransactionAsUnknownInOrder() {
        var first = transaction("tx-1");
        var second = transaction("tx-2");

        List<CategorizedTransaction> result = new UnknownCategorizer().categorize(List.of(first, second));

        assertThat(result).containsExactly(
                new CategorizedTransaction(first, Category.UNKNOWN), new CategorizedTransaction(second, Category.UNKNOWN));
    }

    private static Transaction transaction(String id) {
        return new Transaction(id, "account-a", null, 100, "DKK", TransactionDirection.DEBIT,
                null, null, null, null, List.of());
    }
}
