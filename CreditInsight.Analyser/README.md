# CreditInsight.Analyser

Java analysis service for CreditInsight. It receives the raw provider JSON (session and every transaction page)
from the .NET API over gRPC, and will parse and analyse it. It implements `TransactionAnalysisService` from the shared contract in
`../proto/creditinsight/analysis/v1/analysis.proto`, plus the standard gRPC health check. It is independent of the
.NET solution (`CreditInsight.sln`).

Code in `com.creditinsight.analyser.analysis`:

| | |
|---|---|
| `grpc/TransactionAnalysisGrpcService` | Transport only. Rejects a missing `analysis_id` or `provider_name` with `INVALID_ARGUMENT` and delegates to `TransactionAnalyser`. A request without pages is valid. |
| `TransactionAnalyser` | Interface for the business logic: parsing the provider JSON, summary, status, rule flags. |
| `PlaceholderTransactionAnalyser` | Stand-in that returns `ANALYSIS_STATUS_COMPLETED` with no summary or flags. Replace it with the real analysis. |

| | |
|---|---|
| Java | 25 |
| Build | Maven, through the committed Maven Wrapper (`mvnw`, no global Maven install needed) |
| Framework | Spring Boot 4.1 with its gRPC server starter (Netty) |
| gRPC port | `9090` (`spring.grpc.server.port`) |

## Prerequisites
- JDK 25 on `PATH`, or `JAVA_HOME` pointing to it

## Build and test
```
cd CreditInsight.Analyser
./mvnw verify          # Windows: mvnw.cmd verify
```

## Run
```
./mvnw spring-boot:run
```
or run the packaged jar after `verify`:
```
java -jar target/creditinsight-analyser-0.1.0-SNAPSHOT.jar
```

Check that it is serving (requires [grpcurl](https://github.com/fullstorydev/grpcurl)):
```
grpcurl -plaintext localhost:9090 grpc.health.v1.Health/Check
```
Expected response: `{ "status": "SERVING" }`. Server reflection is enabled, so `grpcurl -plaintext localhost:9090 list`
shows the exposed services.

Call the analysis service:
```
grpcurl -plaintext -d '{"analysis_id":"3f2b8c1e-7a4d-4e9b-9c2a-1d5e6f7a8b9c","provider_name":"Enable Banking","provider_session_json":"{}","provider_response_pages":[{"account_id":"account-1","page_order":0,"raw_json":"{\"transactions\":[]}"}]}' localhost:9090 creditinsight.analysis.v1.TransactionAnalysisService/AnalyseTransactions
```

Requests carry every transaction page of every account, so the inbound message limit is raised to 32MB
(`spring.grpc.server.inbound.message.max-size`).

## Contract code generation
`./mvnw verify` (or `./mvnw generate-sources`) generates the Java messages and gRPC stubs from `../proto` into
`target/generated-sources/protobuf`, through `protobuf-maven-plugin`. Generated code is not committed; edit the
`.proto` file and rebuild.

## Local configuration
Override any setting with an environment variable, e.g. `SPRING_GRPC_SERVER_PORT=9091`. For a local settings
file, create `src/main/resources/application-local.properties` (gitignored) and run with
`--spring.profiles.active=local`.

Package root: `com.creditinsight.analyser`.

`AnalysisCoordinator` connects the JSON parser to a supplied list of analysis rules and returns
flags associated with the input's analysis ID. The gRPC integration is not yet connected; the
proposed raw JSON handoff is documented in `docs/analysis-contract-draft.proto`.

## Transaction input parser

`EnableBankingTransactionParser` accepts the complete JSON payload as a string. It walks
`accounts` → `rawProviderResponsePages` → `transactions` in input order and produces shared
analysis transactions. Each includes the account ID, optional `entry_reference`, zero-based
page and transaction positions, decimal amount, currency, credit/debit indicator, optional
booking, transaction and value dates, and remittance information. Other fields are ignored.
Amounts and directions are preserved separately; the parser does not categorize transactions.

The account ID and entry reference are the preferred source reference. If the entry reference
is absent or blank, the account ID and positions identify the source only within the same,
unchanged stored payload. Missing or null remittance information becomes an empty list;
missing or null dates are absent. Malformed input and invalid required fields fail parsing
without returning partial results. The original provider JSON remains stored by .NET.

## Possible account transfer rule

`PossibleAccountTransferRule` examines each transaction's remittance information for the literal
indicator `overførsel, konto nr`, ignoring case. It returns one `POSSIBLE_ACCOUNT_TRANSFER` flag
per matching transaction, with a reason and source reference. It does not include the full
remittance text in the flag.

This is a text-based review indicator, not proof of a transfer or that both accounts have the
same owner. It may miss differently worded transfers or match descriptions that mention a transfer
without representing one. Reference positions are meaningful only within the unchanged input.
