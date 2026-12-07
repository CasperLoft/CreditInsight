package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.Transaction;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.TransactionDirection;
import java.util.ArrayList;
import java.util.List;
import org.junit.jupiter.api.Test;

class GrpcTransactionAnalyserTest {

    @Test
    void passesMerchantCategoryCodeToRulesAndLeavesItNullWhenAbsent() {
        List<Transaction> seen = new ArrayList<>();
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(List.of(transactions -> {
            seen.addAll(transactions);
            return List.of();
        })));

        analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("tx-1").setMerchantCategoryCode("5411"))
                .addTransactions(transaction("tx-2"))
                .build());

        assertThat(seen).extracting(Transaction::merchantCategoryCode).containsExactly("5411", null);
    }

    private static com.creditinsight.analysis.v1.Transaction.Builder transaction(String id) {
        return com.creditinsight.analysis.v1.Transaction.newBuilder().setTransactionId(id).setAccountId("account-1")
                .setAmountMinor(500).setCurrency("DKK").setDirection(TransactionDirection.TRANSACTION_DIRECTION_DEBIT);
    }
}
