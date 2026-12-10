package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.categorization.TransactionCategorizer;
import com.creditinsight.analyser.analysis.categorization.UnknownCategorizer;
import com.creditinsight.analyser.analysis.rules.AnalysisRule;
import com.creditinsight.analyser.analysis.rules.DebtCollectionRule;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
import java.util.List;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

@Configuration(proxyBeanMethods = false)
class AnalysisConfiguration {
    @Bean
    AnalysisRule possibleAccountTransferRule() { return new PossibleAccountTransferRule(); }

    @Bean
    AnalysisRule debtCollectionRule() { return new DebtCollectionRule(); }

    /** Every transaction is UNKNOWN until a categorization source is integrated (CRED-36). */
    @Bean
    TransactionCategorizer transactionCategorizer() { return new UnknownCategorizer(); }

    @Bean
    AnalysisCoordinator analysisCoordinator(TransactionCategorizer categorizer, List<AnalysisRule> rules) {
        return new AnalysisCoordinator(categorizer, rules);
    }
}
