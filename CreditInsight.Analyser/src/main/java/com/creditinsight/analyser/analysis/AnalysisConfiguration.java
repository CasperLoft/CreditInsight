package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.categorization.TransactionCategorizer;
import com.creditinsight.analyser.analysis.categorization.KeywordCategorizer;
import com.creditinsight.analyser.analysis.rules.AnalysisRule;
import com.creditinsight.analyser.analysis.rules.BudgetThresholds;
import com.creditinsight.analyser.analysis.rules.DebtCollectionRule;
import com.creditinsight.analyser.analysis.rules.GamblingRule;
import com.creditinsight.analyser.analysis.rules.GamblingThresholds;
import com.creditinsight.analyser.analysis.rules.HighFixedCostRatioRule;
import com.creditinsight.analyser.analysis.rules.NegativeDisposableRule;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
import com.creditinsight.analyser.analysis.rules.SpendingExceedsIncomeRule;
import java.util.List;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

@Configuration(proxyBeanMethods = false)
class AnalysisConfiguration {
    @Bean
    AnalysisRule possibleAccountTransferRule() { return new PossibleAccountTransferRule(); }

    @Bean
    AnalysisRule debtCollectionRule() { return new DebtCollectionRule(); }

    @Bean
    AnalysisRule gamblingRule() { return new GamblingRule(GamblingThresholds.PROVISIONAL); }

    @Bean
    AnalysisRule negativeDisposableRule() { return new NegativeDisposableRule(); }

    @Bean
    AnalysisRule highFixedCostRatioRule() { return new HighFixedCostRatioRule(BudgetThresholds.PROVISIONAL); }

    @Bean
    AnalysisRule spendingExceedsIncomeRule() { return new SpendingExceedsIncomeRule(); }

    /** A keyword prototype until the real categorization source is integrated (CRED-34, CRED-36). */
    @Bean
    TransactionCategorizer transactionCategorizer() { return new KeywordCategorizer(); }

    @Bean
    AnalysisCoordinator analysisCoordinator(TransactionCategorizer categorizer, List<AnalysisRule> rules) {
        return new AnalysisCoordinator(categorizer, rules);
    }
}
