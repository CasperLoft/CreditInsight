package com.creditinsight.analyser.analysis;

import com.creditinsight.analyser.analysis.rules.AnalysisRule;
import com.creditinsight.analyser.analysis.rules.PossibleAccountTransferRule;
import com.creditinsight.analyser.input.EnableBankingTransactionParser;
import java.util.List;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

@Configuration(proxyBeanMethods = false)
class AnalysisConfiguration {
    @Bean
    EnableBankingTransactionParser transactionParser() { return new EnableBankingTransactionParser(); }

    @Bean
    AnalysisRule possibleAccountTransferRule() { return new PossibleAccountTransferRule(); }

    @Bean
    AnalysisCoordinator analysisCoordinator(EnableBankingTransactionParser parser, List<AnalysisRule> rules) {
        return new AnalysisCoordinator(parser, rules);
    }
}
