package com.creditinsight.analyser.analysis.budget;

import com.creditinsight.analyser.analysis.model.BudgetRole;
import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.CurrencyBudget;
import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analyser.analysis.model.TransactionDirection;
import java.util.List;
import java.util.Map;
import java.util.TreeMap;

/** Works out the budget per currency from categorized transactions. */
public final class Budgets {
    private Budgets() {
    }

    /**
     * One budget per currency present in the transactions, ordered by currency code. A credit counts as income only in
     * an Income category; a debit counts by its category's role, and a debit in an Income or Excluded category counts
     * nowhere. Overflow fails instead of wrapping.
     */
    public static List<CurrencyBudget> calculate(List<CategorizedTransaction> transactions) {
        Map<String, long[]> sums = new TreeMap<>();
        for (CategorizedTransaction categorized : transactions) {
            Transaction t = categorized.transaction();
            long[] sum = sums.computeIfAbsent(t.currency(), c -> new long[3]);
            int slot = slot(t.direction(), categorized.category().role());
            if (slot >= 0) {
                sum[slot] = Math.addExact(sum[slot], t.amountMinor());
            }
        }
        return sums.entrySet().stream()
                .map(e -> new CurrencyBudget(e.getKey(), e.getValue()[0], e.getValue()[1], e.getValue()[2]))
                .toList();
    }

    private static int slot(TransactionDirection direction, BudgetRole role) {
        if (direction == TransactionDirection.CREDIT) {
            return role == BudgetRole.INCOME ? 0 : -1;
        }
        return switch (role) {
            case FIXED -> 1;
            case VARIABLE -> 2;
            case INCOME, EXCLUDED -> -1;
        };
    }
}
