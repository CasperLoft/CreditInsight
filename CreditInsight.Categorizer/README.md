# CreditInsight Categorizer

Java 25 Spring Boot gRPC service. The shared contract is in `../proto/creditinsight/categorization/v1/categorization.proto`. The scaffold returns an unknown category and source for every descriptor while preserving its ID.

Run `./mvnw clean verify` to generate the contract and run the gRPC health and two-descriptor smoke test. Run `./mvnw spring-boot:run` to start the service on port 9091. On Windows use `mvnw.cmd`.

Aspire starts this service alongside the Analyser. With grpcurl installed, check its health using `grpcurl -plaintext localhost:9091 grpc.health.v1.Health/Check`.
