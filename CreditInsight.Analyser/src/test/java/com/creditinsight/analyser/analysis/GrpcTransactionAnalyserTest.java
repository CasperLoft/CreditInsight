package com.creditinsight.analyser.analysis;

import static org.assertj.core.api.Assertions.assertThat;

import com.creditinsight.analyser.analysis.model.CategorizedTransaction;
import com.creditinsight.analyser.analysis.model.Category;
import com.creditinsight.analyser.analysis.rules.DebtCollectionRule;
import com.creditinsight.analysis.v1.AnalysisRequest;
import com.creditinsight.analysis.v1.FlagSeverity;
import com.creditinsight.analysis.v1.Transaction;
import com.creditinsight.analysis.v1.TransactionDirection;
import java.util.List;
import org.junit.jupiter.api.Test;

class GrpcTransactionAnalyserTest {
    @Test
    void mapsSeverityAndEveryTransactionIdOfAFlagToTheContract() {
        var analyser = new GrpcTransactionAnalyser(new AnalysisCoordinator(
                txs -> txs.stream().map(t -> new CategorizedTransaction(t, Category.DEBT_COLLECTION)).toList(),
                List.of(new DebtCollectionRule())));

        var result = analyser.analyse(AnalysisRequest.newBuilder().setAnalysisId("analysis-1")
                .addTransactions(transaction("tx-1")).addTransactions(transaction("tx-2")).build());

        assertThat(result.getFlagsList()).singleElement().satisfies(flag -> {
            assertThat(flag.getRuleId()).isEqualTo("DEBT_COLLECTION");
            assertThat(flag.getSeverity()).isEqualTo(FlagSeverity.FLAG_SEVERITY_HIGH);
            assertThat(flag.getTransactionIdsList()).containsExactly("tx-1", "tx-2");
        });
    }

    private static Transaction transaction(String id) {
        return Transaction.newBuilder().setTransactionId(id).setAccountId("account-a").setAmountMinor(100)
                .setCurrency("DKK").setDirection(TransactionDirection.TRANSACTION_DIRECTION_DEBIT).build();
    }
}
