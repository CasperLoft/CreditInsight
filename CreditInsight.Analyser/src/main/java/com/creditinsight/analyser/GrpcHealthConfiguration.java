package com.creditinsight.analyser;

import io.grpc.BindableService;
import io.grpc.protobuf.services.HealthStatusManager;
import org.springframework.context.annotation.Bean;
import org.springframework.context.annotation.Configuration;

/**
 * Exposes the standard gRPC health service (grpc.health.v1.Health).
 *
 * <p>Spring Boot only starts the gRPC server when an application {@link BindableService} exists, and its
 * auto-configured health service does not count. Registering it here keeps the server running before the
 * first analysis service exists. Once one does, this class can be replaced by Spring's health auto-configuration.
 */
@Configuration(proxyBeanMethods = false)
class GrpcHealthConfiguration {

    @Bean
    HealthStatusManager healthStatusManager() {
        // A new manager reports SERVING for the overall ("") service.
        return new HealthStatusManager();
    }

    @Bean
    BindableService grpcHealthService(HealthStatusManager healthStatusManager) {
        return healthStatusManager.getHealthService();
    }
}
