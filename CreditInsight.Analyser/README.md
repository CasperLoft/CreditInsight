# CreditInsight.Analyser

Java analysis service for CreditInsight. It receives normalized, provider-neutral transactions from the .NET API over
gRPC and runs analysis rules over them. It never sees provider JSON: the API parses and normalizes the bank data. It
implements `TransactionAnalysisService` from the shared contract in
`../proto/creditinsight/analysis/v1/analysis.proto`, plus the standard gRPC health check. It is independent of the
.NET solution (`CreditInsight.sln`).

Code in `com.creditinsight.analyser.analysis`:

| | |
|---|---|
| `grpc/TransactionAnalysisGrpcService` | Transport only. Rejects a missing `analysis_id` with `INVALID_ARGUMENT` and delegates to `TransactionAnalyser`. A request without transactions is valid. |
| `TransactionAnalyser` | Interface for the business logic: summary (transaction count and currency totals), status, rule flags. |
| `GrpcTransactionAnalyser` | Validates and maps contract transactions to the model, and analysis results back to the shared contract. A transaction with a missing ID, account or currency, a negative amount, an unknown direction or an invalid date is rejected with `INVALID_ARGUMENT`; the message names the field, never its value. |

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
grpcurl -plaintext -d '{"analysis_id":"3f2b8c1e-7a4d-4e9b-9c2a-1d5e6f7a8b9c","transactions":[{"transaction_id":"0b5f7c6e-1d2a-4b3c-8e9f-a1b2c3d4e5f6","account_id":"account-1","amount_minor":50000,"currency":"DKK","direction":"TRANSACTION_DIRECTION_DEBIT","remittance_information":["Overførsel, konto nr. 12345678"]}]}' localhost:9090 creditinsight.analysis.v1.TransactionAnalysisService/AnalyseTransactions
```

## Contract code generation
`./mvnw verify` (or `./mvnw generate-sources`) generates the Java messages and gRPC stubs from `../proto` into
`target/generated-sources/protobuf`, through `protobuf-maven-plugin`. Generated code is not committed; edit the
`.proto` file and rebuild. When a message is removed from the contract, run `./mvnw clean verify`: the incremental
build keeps stale generated classes.

## Local configuration
Override any setting with an environment variable, e.g. `SPRING_GRPC_SERVER_PORT=9091`. For a local settings
file, create `src/main/resources/application-local.properties` (gitignored) and run with
`--spring.profiles.active=local`.

Package root: `com.creditinsight.analyser`.

`AnalysisCoordinator` works out the period and per-currency totals of the transactions and runs a supplied list of
analysis rules over them, returning all of it associated with the analysis ID. The gRPC result reports the transaction
count, the period, the currency totals and completed status; it does not assess data sufficiency.

## Currency totals

`CurrencyTotals` sums `amountMinor` per currency: credits into `totalInMinor`, debits into `totalOutMinor`, both as
non-negative minor units. `discretionaryMinor` is what is left to spend, `totalInMinor - totalOutMinor`, and is
negative when more went out than came in. Fixed expenses (housing, rent, utilities) are not yet categorized, so for now
it is the net cash flow; once they are, they are subtracted here, so the rule stays in one place.

Currencies are never converted or combined, so there is one total per currency present, ordered by currency code; no
transactions gives no totals. Codes are grouped case-insensitively and reported in upper case. A total that does not
fit in a 64-bit integer is rejected with `INVALID_ARGUMENT` rather than wrapping.

Transfers between the customer's own accounts count both in and out; nothing is excluded or categorized.

## Period

`AnalysisPeriods` reports the first and last date the transactions cover, both inclusive, as `period_start` and
`period_end` (`yyyy-MM-dd`). Each transaction is dated by its booking date, else its transaction date, else its value
date; undated transactions are left out. Both fields are absent when no transaction has a date. The period is what the
data covers, not the lookback window the API asked the bank for.

## Transactions

`analysis.model.Transaction` is the provider-neutral input to every rule: a stable `transactionId`, account ID,
optional `entryReference`, absolute `amountMinor` in minor units, currency, `TransactionDirection` (credit or debit),
optional booking, transaction and value dates, optional counterparty, and the description lines in their original
order. Amounts and directions are kept separate. The Analyser does not know about provider pages or the stored raw
data; flags point at transactions by `transactionId` alone.

## Categories

Rules read categorized transactions (`CategorizedTransaction`): each transaction with exactly one `Category` from the
closed list on the Confluence page *Transaction categories and analysis flags* (taxonomy version 2). Rules decide on
the category only, never on the bank text, and are deterministic: AI may help assign categories, but never raises a
flag or sets its severity.

Categories come through the `categorization.TransactionCategorizer` interface, which returns one result per
transaction in the same order (the coordinator rejects anything else). Where categories are produced is not decided
yet (CRED-34), so the only implementation is `UnknownCategorizer`: every transaction is `UNKNOWN`, and category rules
raise nothing in a real run until a categorization source is integrated (CRED-36). Tests supply categories directly.

`UNKNOWN` means no category could be assigned with confidence. No rule treats it as any other category.

## Flags

Each flag has a rule code, an explanation with the figures behind it, the reason (the rule that triggered), a severity
(`LOW`, `MEDIUM` or `HIGH`), and the IDs of every transaction that caused it. No flag rejects an application on its
own: flags support the employee who assesses the guarantee.

| Code | Raised when | Severity | Transactions listed |
|---|---|---|---|
| `DEBT_COLLECTION` | Any transaction is categorized `DEBT_COLLECTION` (inkasso agencies, Gældsstyrelsen) | High | All `DEBT_COLLECTION`, in input order |
| `POSSIBLE_ACCOUNT_TRANSFER` | The description contains `overførsel, konto nr` (see below) | Medium | The matching transaction, one flag each |

`DEBT_COLLECTION` raises one flag per analysis. Its explanation gives the number of transactions and their total per
currency, for example *2 transactions with debt collection (inkasso or Gældsstyrelsen) in the period, totalling
1750.50 DKK.* It has no thresholds. Credits categorized `DEBT_COLLECTION` count too: any contact with debt collection
is worth reviewing.

## Possible account transfer rule

`PossibleAccountTransferRule` examines each transaction's remittance information for the literal
indicator `overførsel, konto nr`, ignoring case. It returns one `POSSIBLE_ACCOUNT_TRANSFER` flag
per matching transaction, severity medium, with a reason and the transaction's ID. It does not include the full
remittance text in the flag.

This is a text-based review indicator, not proof of a transfer or that both accounts have the
same owner. It may miss differently worded transfers or match descriptions that mention a transfer
without representing one.
