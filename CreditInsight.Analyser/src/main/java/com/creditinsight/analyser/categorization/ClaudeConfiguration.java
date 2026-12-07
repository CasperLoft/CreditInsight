package com.creditinsight.analyser.categorization;

import com.anthropic.client.AnthropicClient;
import com.anthropic.client.okhttp.AnthropicOkHttpClient;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

/**
 * The Claude API client used for transaction categorization. Credentials come from the environment
 * ({@code ANTHROPIC_API_KEY}, which the Aspire AppHost sets from its user secrets); none are configured here.
 */
@Configuration(proxyBeanMethods = false)
class ClaudeConfiguration {
    @Bean(destroyMethod = "close")
    AnthropicClient anthropicClient() {
        return AnthropicOkHttpClient.fromEnv();
    }
}
