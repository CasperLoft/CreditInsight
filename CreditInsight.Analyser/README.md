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
When running the Analyser outside Aspire, override its gRPC port with an environment variable, for example
`SPRING_GRPC_SERVER_PORT=9092`. The Counterparties service uses port 9091 by default. For a local settings file,
create `src/main/resources/application-local.properties` (gitignored) and run with
`--spring.profiles.active=local`.

Package root: `com.creditinsight.analyser`.

`AnalysisCoordinator` works out the period and per-currency totals of the transactions and runs a supplied list of
analysis rules over them, returning all of it associated with the analysis ID. The gRPC result reports the transaction
count, the period, the currency totals and completed status; it does not assess data sufficiency.

## Currency totals

`CurrencyTotals` sums `amountMinor` per currency: credits into `totalInMinor`, debits into `totalOutMinor`, both as
non-negative minor units. `discretionaryMinor` is the net cash flow, `totalInMinor - totalOutMinor`, and is negative
when more went out than came in. It counts every transaction; the budget below is the categorized view.

Currencies are never converted or combined, so there is one total per currency present, ordered by currency code; no
transactions gives no totals. Codes are grouped case-insensitively and reported in upper case. A total that does not
fit in a 64-bit integer is rejected with `INVALID_ARGUMENT` rather than wrapping.

Transfers between the customer's own accounts count both in and out; categorization does not change totals yet.

## Budget

`budget.Budgets` works out the budget per currency from the categories, in minor units over the analysed period, and
the contract carries it on each `CurrencyTotal`:

| Field | Definition |
|---|---|
| `income_minor` | Credits in an `INCOME_*` category. `UNKNOWN` credits, refunds, winnings, loan payouts and transfers are never income. |
| `fixed_costs_minor` | Debits in a fixed-cost category: housing, utilities, insurance, childcare, fixed transport, loan and BNPL repayments, child support, tax, subscriptions, debt collection |
| `variable_spending_minor` | Debits in a variable category, including `UNKNOWN` and gambling |
| `disposable_minor` | Income − fixed costs |
| `remaining_minor` | Income − fixed costs − variable spending |

Debits in an Excluded category (own-account and person-to-person transfers, refunds) count nowhere. `Category.role()`
holds each category's budget role, from the Confluence taxonomy. Credits left `UNKNOWN` are summed as unrecognized
credits: not in the contract, they decide whether income may be incomplete (see [Budget flags](#budget-flags)).

## Period

`AnalysisPeriods` reports the first and last date the transactions cover, both inclusive, as `period_start` and
`period_end` (`yyyy-MM-dd`). Each transaction is dated by its booking date, else its transaction date, else its value
date; undated transactions are left out. Both fields are absent when no transaction has a date. The period is what the
data covers, not the lookback window the API asked the bank for.

## Transactions

`analysis.model.Transaction` is the provider-neutral input to every rule: a stable `transactionId`, account ID,
optional `entryReference`, absolute `amountMinor` in minor units, currency, `TransactionDirection` (credit or debit),
optional booking, transaction and value dates, optional counterparty, the description lines in their original
order, an optional original MCC, and the merchant categorization result. Amounts and directions are kept separate. The
Analyser does not know about provider pages or the stored raw data; flags point at transactions by `transactionId` alone.

## Categories

Rules read categorized transactions (`CategorizedTransaction`): each transaction with exactly one `Category` from the
closed list on the Confluence page *Transaction categories and analysis flags* (taxonomy version 2). Rules decide on
the category only, never on the bank text, and are deterministic: AI may help assign categories, but never raises a
flag or sets its severity.

Categories come through the `categorization.TransactionCategorizer` interface, which returns one result per
transaction in the same order (the coordinator rejects anything else). The implementation, `KeywordCategorizer`, first
uses the merchant label from the Counterparties service (see *Merchant categorization* below), through `MerchantLabelCategories`:

| Merchant label | Debit | Credit |
|---|---|---|
| `GAMBLING_OPERATOR` | `GAMBLING` | `GAMBLING_WINNINGS` |
| `DEBT_COLLECTION_AGENCY` | `DEBT_COLLECTION` | — |
| `GROCERY_RETAILER` | `GROCERIES` | — |
| `FOOD_SERVICE` | `RESTAURANTS_AND_TAKEAWAY` | — |
| `MOTOR_FUEL_RETAILER`, `EV_CHARGING_PROVIDER` | `TRANSPORT_VARIABLE` | — |
| `AIR_CARRIER`, `LODGING_PROVIDER`, `AUTO_RENTAL_PROVIDER` | `LEISURE_AND_TRAVEL` | — |
| `UTILITY_PROVIDER` | `UTILITIES` | — |
| `CASH_DISBURSEMENT` | `CASH_WITHDRAWAL` | — |

A credit from any other merchant may be a refund, so it gets no category from the label. A transaction with no label,
an `UNKNOWN` label or a credit marked — above falls back to deterministic patterns in the description. No pattern
names a merchant: recognizing gambling operators, inkasso agencies and utility providers by name belongs to the
Counterparties service, which does not do it yet.

| Pattern | Category |
|---|---|
| A credit whose description has the word `LØN` | `INCOME_SALARY` |
| A credit described as børne- og ungeydelse | `INCOME_PUBLIC_BENEFIT` |
| A Betalingsservice debit (`BS …`) for husleje | `HOUSING_RENT` |
| A Betalingsservice debit for SFO, daginstitution, vuggestue, børnehave or dagpleje | `CHILDCARE` |
| A Betalingsservice debit for a forsikring or an a-kasse | `INSURANCE` (an a-kasse never reveals union membership) |
| A Betalingsservice debit for el, energi, varme, vand, internet, bredbånd or mobil | `UTILITIES` |
| A debit for a pendlerkort or periodekort | `TRANSPORT_FIXED` |
| A debit without an MCC for a rykker…, overtræk…, morarente…, returgebyr, afvisningsgebyr or for sen betaling (checked before the Betalingsservice patterns) | `PENALTY_FEES` |
| An otherwise `UNKNOWN` debit and credit, both without an MCC and both described as a transfer (overført…, overførsel…, egen konto, egne konti), of equal amount and currency, on two different accounts, at most 3 days apart | `TRANSFER_OWN_ACCOUNT` (both) |
| Anything else | `UNKNOWN` |

Words match as whole words, so a short word never matches inside another. Bank MCCs come mostly on card payments, so
transfers, Betalingsservice debits and income get their category from the patterns, and gambling, debt collection
and cash withdrawals are only recognized through an MCC (7800–7802 and 7995, 7322, 6010 and 6011). Until the
Counterparties service recognizes merchants by name, gambling payouts, gambling paid through Betalingsservice and debt collection paid by transfer or Betalingsservice stay
`UNKNOWN`.

`UNKNOWN` means no category could be assigned with confidence. No rule treats it as any other category.

## Flags

Each flag has a rule code, an explanation with the figures behind it, the reason (why it has its severity), a severity
(`LOW`, `MEDIUM` or `HIGH`), and the IDs of every transaction that caused it. No flag rejects an application on its
own: flags support the employee who assesses the guarantee.

The explanation and reason are written for that employee, not for developers: plain language, one fact or criterion
per line (separated by `\n`, so a client can show them as a list), and amounts and figures in Danish style
(`12.677 DKK`, `52,9%`).

| Code | Raised when | Severity | Transactions listed |
|---|---|---|---|
| `DEBT_COLLECTION` | Any transaction is categorized `DEBT_COLLECTION` (inkasso agencies, Gældsstyrelsen) | High | All `DEBT_COLLECTION`, in input order |
| `GAMBLING` | Any transaction is categorized `GAMBLING` | Low, Medium or High (see below) | All `GAMBLING` and `GAMBLING_WINNINGS`, in input order |
| `NEGATIVE_DISPOSABLE` | Fixed costs exceed income, per currency | High; Low when income may be incomplete | All fixed-cost debits in the currency |
| `HIGH_FIXED_COST_RATIO` | Fixed costs exceed 50% of income (provisional), and do not exceed income | Medium; Low when income may be incomplete | All fixed-cost debits in the currency |
| `SPENDING_EXCEEDS_INCOME` | Income − fixed costs − variable spending is negative, and fixed costs do not exceed income | Medium; Low when income may be incomplete | None: a summary flag |
| `HIGH_CASH_WITHDRAWAL` | `CASH_WITHDRAWAL` debits exceed 15% of spending (fixed costs plus variable spending), per currency (provisional) | Low | The cash withdrawals in the currency |
| `PENALTY_FEES` | 3 or more `PENALTY_FEES` debits in the period (provisional) | Medium | All `PENALTY_FEES` debits, in input order |
| `POSSIBLE_ACCOUNT_TRANSFER` | The description contains `overførsel, konto nr` (see below) | Medium | The matching transaction, one flag each |
| `CATEGORIZATION_INCOMPLETE` | The Counterparties service was unavailable or did not complete (categorization status not complete) | Medium | None: a summary flag |

`DEBT_COLLECTION` raises one flag per analysis. Its explanation gives the number of transactions and their total per
currency, for example *2 transactions with debt collection (inkasso or Gældsstyrelsen) in the period, totalling
1750.50 DKK.* It has no thresholds. Credits categorized `DEBT_COLLECTION` count too: any contact with debt collection
is worth reviewing.

`HIGH_CASH_WITHDRAWAL` takes its threshold from Danish payment habits, not from the test personas
(`CashWithdrawalThresholds.PROVISIONAL`). Danmarks Nationalbank put cash at about 7% of the value of payments in
physical trade in 2025. Rent, bills and online shopping are paid digitally, so a typical applicant's cash share of all
spending is lower still; 15% is about twice the national share. Exactly 15% raises nothing.

`PENALTY_FEES` finds fees by fee words only, never by merchant, and only on debits without an MCC: banks and creditors
book fees themselves, so a card payment described "OVERTRÆK TIL SOFA" stays a purchase. Plain "gebyr" or "renter" is not
enough, since card fees and loan interest are not penalties. The threshold comes from renteloven § 9 b, which allows a
reminder fee for at most three reminders about the same claim (`PenaltyFeeThresholds.PROVISIONAL`). The count spans
currencies; the totals in the explanation are per currency.

### Gambling

`GamblingRule` raises one flag when any transaction is `GAMBLING`. It describes spending; it does not assess gambling
addiction. Winnings never count as income: they only reduce the net loss. Amounts are compared per currency.

| Metric | Definition |
|---|---|
| Monthly spend | Sum of `GAMBLING` × 30.4375 ÷ days in the period |
| Share of income | Sum of `GAMBLING` ÷ sum of credits in an `INCOME_*` category, same currency. Not available without income; `UNKNOWN` credits are never income. When income may be incomplete (unrecognized credits ≥ 10% of income), the share is given against recognized income and does not raise the severity. |
| Net | `GAMBLING` − `GAMBLING_WINNINGS` over the period. Payouts by transfer carry no MCC and are rarely identified, so without any `GAMBLING_WINNINGS` the explanation gives the amount staked and says no winnings were identified. |
| Gambling days per month | Distinct days with a `GAMBLING` transaction × 30.4375 ÷ days in the period, counting a period shorter than a month as one month |
| Trend | `GAMBLING` in the last third of the period ÷ the first third |
| Repeat-deposit days | Days with `repeatDepositCount` or more `GAMBLING` transactions |

Severity, with the thresholds in `GamblingThresholds.PROVISIONAL`. The values are open on Confluence and were picked
against the Mock ASPSP personas:

| Severity | Raised when |
|---|---|
| High | Share of income ≥ 15%, or 3 or more days with 3 or more deposits, or a trend ≥ 2× when already Medium |
| Medium | Share of income ≥ 5%, or ≥ 5 gambling days per month |
| Low | Any other gambling (Confluence's *Info*; the contract has no info severity) |

The trend only raises an already Medium flag, because small amounts make it noisy. With the personas (last 90 days of
the generated data, ending 10 December 2026, or 8 December for Mette) and the Counterparties service running, Mikkel is High
(12 repeat-deposit days, trend 3.1×; his payouts arrive by transfer and are unrecognized credits of about 19% of his
income, so his 50.9% share does not count), Mette is Low (1.0%, 7 gambling days) and Sofie and Henrik raise
nothing. Their gambling deposits carry MCC 7995; their payouts and Danske Spil subscriptions carry none, so they are
not counted. The explanation reads, for Mikkel, one line each:

- *Spends about 12.327 DKK a month on gambling, which is 50,9% of recognized income. Some money coming in was not
  recognized as income, so the real share may be lower.*
- *Paid 5 different gambling companies on 37 different days.*
- *Staked 36.450 DKK in total. No winnings were identified; winnings paid by bank transfer are often not recognized.*
- *Gambling (DKK) in the last third of the period was 3,1 times the first third.*
- *On 12 days there were 3 or more gambling deposits on the same day.*

Open on Confluence: whether gambling should be a flag of its own at all, which needs DPIA evidence that it predicts
risk beyond the amount spent.

### Budget flags

`NEGATIVE_DISPOSABLE`, `HIGH_FIXED_COST_RATIO` and `SPENDING_EXCEEDS_INCOME` read the budget above and decide on the
period totals; the explanation gives monthly averages (× 30.4375 ÷ days in the period). At most one of them is raised
per currency, the most severe. None is raised without categorized income in the currency, since a salary the
categorizer missed would otherwise make every budget look negative. The fixed-cost share threshold is in
`BudgetThresholds.PROVISIONAL`.

Income may also be only partly recognized, for example a salary with a pension the categorizer missed. When credits
left `UNKNOWN` reach 10% of recognized income in the currency (provisional, `BudgetThresholds.unrecognizedCreditPct`),
a budget flag is still raised but at Low severity, and its explanation adds *Income may be incomplete: another … DKK
per month came in that was not recognized as income.*

Because the window is 90 days counted back from the fetch, it can hold one more rent payment than salary payments, or
the other way round. Period totals then overstate or understate the budget by up to one month's amount.

With the same personas, Henrik raises `SPENDING_EXCEEDS_INCOME` (*Spending exceeds income by 3047 DKK per month:
income 30438 DKK, fixed costs 12350 DKK and other spending 21135 DKK.*), Mikkel raises it at Low beside `GAMBLING`
because of his unrecognized payouts, and Sofie
and Mette raise no budget flag. None reaches 50% fixed costs; Mette is closest at 48.6%.

## Possible account transfer rule

`PossibleAccountTransferRule` examines each transaction's remittance information for the literal
indicator `overførsel, konto nr`, ignoring case. It returns one `POSSIBLE_ACCOUNT_TRANSFER` flag
per matching transaction, severity medium, with a reason and the transaction's ID. It does not include the full
remittance text in the flag.

This is a text-based review indicator, not proof of a transfer or that both accounts have the
same owner. It may miss differently worded transfers or match descriptions that mention a transfer
without representing one.

## Merchant categorization

The Analyser calls the separate Counterparties service synchronously before running rules. Configure
`COUNTERPARTIES_ADDRESS` (default `localhost:9091`) and `COUNTERPARTIES_TIMEOUT` (default `PT12S`);
Aspire supplies the endpoint. Transaction IDs must be unique within an analysis and are used as
descriptor IDs. Results are joined by ID and exposed with the original MCC, Visa evidence,
merchant label and its source and explanation. Missing, duplicate, unexpected, or inconsistent
results and service failures produce unknown results and an unknown batch status. An older
Counterparties service response without `incomplete` also has unknown status. Whenever the status is not complete, the
analysis still completes and adds a `CATEGORIZATION_INCOMPLETE` flag, since gambling, debt collection and cash
withdrawals by card may then be missing from the flags.

AI fallback requires `COUNTERPARTIES_AI_ENABLED=true` on the Analyser and
`ai_fallback_enabled=true` on the analysis request. The local Aspire stack enables both, and
`AnalysisService:AiFallbackEnabled` controls the .NET request. Configure a Claude API key and model
for provider calls. Only the counterparty is used as merchant text. An omitted or valid unmapped MCC
may be eligible for AI; blank and malformed MCCs are excluded. When fallback is disabled, unknown
labels do not by themselves make categorization incomplete.
The .NET bank-data pipeline forwards valid MCCs, including leading zeroes. It omits missing and
JSON `null` values and sends an empty MCC for supplied invalid values, keeping them out of AI fallback. Valid unmapped MCCs are eligible for fallback when merchant text is available.
SQL stores valid MCCs. The original invalid value stays in the raw input blob. Self-reported AI confidence
is uncalibrated.
