# CreditInsight

.NET 10 API. Layers: `Domain` <- `Application` <- `Infrastructure`, hosted by `Api`.

The transaction analysis service is a separate Java 25 / Spring Boot gRPC service in
[`CreditInsight.Analyser`](CreditInsight.Analyser/README.md). Its build, test and run instructions are in that README.

## Prerequisites
- .NET SDK 10 (pinned in `global.json`)
- Docker Desktop (or another Aspire-supported OCI container runtime)
- JDK 25 for the Java services (the AppHost starts them through their Maven wrappers; see the [analyser README](CreditInsight.Analyser/README.md))

## Local setup
Secrets are per developer and live in user-secrets, never in git. The Aspire AppHost starts
the local Microsoft SQL Server container and an Azurite (Azure Storage emulator) container, applies local
migrations, starts the Java analyser on port 9090 and the API, and opens the Aspire dashboard. The API waits for the
database, blob storage and the analyser.
It also starts Counterparties on port 9091. Both Java services run Maven `clean` before startup to remove stale
generated classes; this adds build time to each Aspire start.

```
dotnet user-secrets set "Parameters:sql-password" "<a strong local SQL Server password>" --project CreditInsight.AppHost
dotnet user-secrets set "EnableBanking:ApplicationId" "<app id>" --project CreditInsight.Api
dotnet user-secrets set "EnableBanking:PrivateKeyPath" "<absolute path to your .pem>" --project CreditInsight.Api
dotnet run --project CreditInsight.AppHost
```

The AppHost provides `ConnectionStrings:CreditInsight`, `ConnectionStrings:blobs` and `AnalysisService:Address` to
the API. Azurite uses its public development key, so there is no storage secret to set. To run the API without
Aspire, configure those connection strings with user-secrets or environment variables instead, and start
the analyser yourself (`cd CreditInsight.Analyser && ./mvnw spring-boot:run`).
Do not commit either the SQL password or a real connection string.

### Read an analysis result

The local Backoffice can retrieve a stored result using its analysis ID. This unauthenticated endpoint is mapped
only in Development; use synthetic data locally and agree on authentication and access control before wider exposure.

After starting the AppHost, open [Swagger UI](https://localhost:7118/swagger) in a browser. Expand
`GET /api/analyses/{analysisId}/result`, select **Try it out**, enter an ID from a completed sandbox analysis,
and select **Execute**. An unknown ID returns `404`. The UI is available only in Development.

```http
GET /api/analyses/3f2b8c1e-1111-4222-8333-444444444444/result
Accept: application/json
```

An example `200 OK` response:

```json
{
  "analysisId": "3f2b8c1e-1111-4222-8333-444444444444",
  "status": "Completed",
  "summary": {
    "transactionCount": 1,
    "currencyTotals": [{ "currency": "DKK", "totalInMinor": 1000, "totalOutMinor": 0, "discretionaryMinor": 1000 }],
    "period": { "start": "2026-11-03", "end": "2026-11-03" }
  },
  "flags": [{
    "ruleId": "POSSIBLE_ACCOUNT_TRANSFER",
    "explanation": "The description suggests a transfer between accounts, possibly the applicant's own.\nCheck whether it is income or only money moved between own accounts.",
    "reason": "The description contains \"overførsel, konto nr\" (transfer, account number).",
    "severity": "Medium", "transactionIds": ["6f1c2b9a-0d3e-5a47-8b21-9c4e7d5f1a30"]
  }]
}
```

Explanations and reasons are written for the employee who assesses the guarantee: one fact or criterion per line,
separated by `\n`, with amounts and figures in Danish style (`12.677 DKK`, `52,9%`). See
[Flags](CreditInsight.Analyser/README.md#flags) in the analyser README.

Status and severity are strings. A missing result returns `404`, whether the analysis ID is unknown or its result
has not been stored yet. A read failure returns a generic `500` problem response. Raw provider responses are not
included. The endpoint is also described in `/openapi/v1.json` in Development.

### Browse and delete analyses

In Development the API can also list stored analyses, show the transactions that flags refer to, and delete an
analysis. Like the result endpoint, these are unauthenticated and not mapped outside Development.

| Request | Returns |
|---|---|
| `GET /api/analyses?take=50` | Stored analyses, most recently retrieved first. `take` defaults to 50 and allows 1 to 200; other values get `400` |
| `GET /api/analyses/{analysisId}/transactions` | The analysis's normalized transactions in raw-data order (account, page, index). An unknown analysis gets `404`; one without transactions gets an empty list |
| `DELETE /api/analyses/{analysisId}` | `204` after deleting the analysis, its result, its transactions and its raw data blob. An unknown analysis gets `404` |

An example list response:

```json
[{
  "analysisId": "3f2b8c1e-1111-4222-8333-444444444444",
  "providerName": "Enable Banking",
  "accountHolderName": "Sofie Nielsen",
  "retrievedAtUtc": "2026-12-10T09:14:03+00:00",
  "transactionCount": 42,
  "status": "Completed",
  "analysedAtUtc": "2026-12-10T09:14:05+00:00"
}]
```

`status` and `analysedAtUtc` are null while no result has been stored. `accountHolderName` is the `name` of the
authorized accounts in the Enable Banking session, joined when they differ; it is null when the bank gave none and for
analyses stored before it was kept. Each transaction has the `transactionId` that
flags list in `transactionIds`, its amount in minor units with a `direction` of `Credit` or `Debit`, currency, dates,
counterparty, `remittanceInformation` lines, merchant category code and its `provenance` in the raw data.

Delete removes the database rows first and the blob last, so a row never points to a missing blob. If the blob cannot
be deleted, the request gets a generic `500` problem response, the rows stay deleted, and the orphan cleanup removes
the blob later. Failures in any of these endpoints return a generic `500` problem response without internal details.
Example requests are in `CreditInsight.Api/CreditInsight.http`.

### Read stored raw data

In Development the API serves the Enable Banking responses stored for an analysis, so they can be read without a
blob storage browser:

| Request | Returns |
|---|---|
| `GET /dev/analyses/{analysisId}/raw` | Metadata and a link to the session response and every transaction page, grouped by account in retrieval order |
| `GET /dev/analyses/{analysisId}/raw/session` | The session response |
| `GET /dev/analyses/{analysisId}/raw/accounts/{accountId}/pages/{pageOrder}` | One transaction page; `accountId` is the Enable Banking account UID (URL-escaped), `pageOrder` starts at 0 |

Responses are served byte for byte as Enable Banking returned them. Each analysis row keeps the SHA-256 of its blob,
and every read checks it: a blob changed in storage gets a 500 problem response instead of its content. An unknown
analysis or page gets 404. Example requests are in `CreditInsight.Api/CreditInsight.http`, and the endpoints are in
the OpenAPI document at `/openapi/v1.json`.

These endpoints are not mapped outside Development, because the API has no authentication yet.

### Reset local data

The SQL Server and Azurite data volumes survive AppHost restarts. To remove all local POC data, stop the
AppHost and delete the Docker volumes whose names end in `-sql-data` and `-storage-data` (listed by
`docker volume ls`). Delete both together: an analysis row without its blob cannot be read.
This is destructive and cannot be undone.

To remove a single analysis instead, use `DELETE /api/analyses/{analysisId}` (see
[Browse and delete analyses](#browse-and-delete-analyses)). That cannot be undone either.

Microsoft SQL Server's Linux container is x64-only. On Apple Silicon it runs under unsupported
emulation; use an Azure SQL connection string through user-secrets if that proves unreliable.

Keep the `.pem` outside the repo (`*.pem`, `*.key`, `*.pfx` are gitignored as a safety net).
Each developer should use their own Enable Banking application/key, or get the shared one via the team password manager, not chat or email.

The app refuses to start if `EnableBanking:ApplicationId`, its HTTPS callback URL, or exactly one private-key source is missing.

## Enable Banking JWT
`IEnableBankingJwtProvider.GetToken()` returns an RS256 JWT (`kid` = application ID, `iss=enablebanking.com`,
`aud=api.enablebanking.com`), cached until 5 minutes before expiry.

## Enable Banking sandbox POC

1. Register a **Sandbox** application in the Enable Banking control panel. Whitelist this exact callback URL:
   `https://localhost:7118/api/open-banking/callback`.
2. Save the downloaded private `.pem` file outside this repository and configure its absolute path with User Secrets above.
3. Start everything with `dotnet run --project CreditInsight.AppHost`, then select **Start sandbox flow (DK, Nordea)**
   on the API resource in the Aspire dashboard. Alternatively, open this URL in a browser (replace the bank with an
   ASPSP name valid for the selected country):

   ```
   https://localhost:7118/api/open-banking/authorizations?country=DK&aspspName=Nordea
   ```

To test with known data instead of a bank's own sandbox data, use Enable Banking's Mock ASPSP and the personas in
[`tools/mock-aspsp`](tools/mock-aspsp/README.md). Upload a persona's file in the control panel first, then open:

```
https://localhost:7118/api/open-banking/authorizations?country=DK&aspspName=Mock%20ASPSP
```

The endpoint redirects to Enable Banking. After the user finishes or cancels consent, Enable Banking returns to the
callback, and `OpenBankingAnalysisOrchestrator` runs these steps, synchronously and in this order:

1. Creates the `analysisId` that identifies this run in logs, the database and the gRPC call.
2. Creates the provider session and fetches every transaction page of every authorized account from the preceding
   90 days, following each continuation key. A raw provider response page is one complete paginated HTTP response,
   not an individual bank transaction.
3. Stores the session and every page unaltered as one analysis input, keyed by `analysisId`.
4. Reads the stored input back and normalizes it in .NET (`EnableBankingTransactionNormalizer`) into provider-neutral
   transactions, then stores them as one row each in the `Transactions` table before analysis is requested.
5. Sends those transactions to the analyser over gRPC and stores its result. The analyser never receives provider
   JSON or page positions.

The applicant's browser then shows a Danish confirmation page in Keyhole's style (`CallbackPage`). It greets the
applicant by the first name of the account holder when the bank gives one, says that the bank data was received, and
says that Keyhole will be in touch. It never shows the analysis or bank data, and it is not cached. To see the
analysis, find the newest run with `GET /api/analyses` and open it with the result endpoint described above, which
returns the analysis, not the raw provider data:

```json
{
  "analysisId": "3f2b8c1e-…",
  "status": "Completed",
  "summary": {
    "transactionCount": 42,
    "currencyTotals": [{ "currency": "DKK", "totalInMinor": 2500000, "totalOutMinor": 1874550, "discretionaryMinor": 625450 }],
    "period": { "start": "2026-09-01", "end": "2026-11-30" }
  },
  "flags": [{
    "ruleId": "POSSIBLE_ACCOUNT_TRANSFER",
    "explanation": "…",
    "reason": "…",
    "severity": "Unknown",
    "transactionIds": ["6f1c2b9a-0d3e-5a47-8b21-9c4e7d5f1a30"]
  }]
}
```

`transactionIds` are the stable IDs of rows in the `Transactions` table. The ID is derived from the analysis, the
account and the bank's `entry_reference`, so normalizing the same stored input again gives the same IDs. A transaction
without a reference, or one that repeats a reference already seen in the same account, gets an ID derived from its
position in the stored input instead.

Each `Transactions` row has one amount in minor units (absolute, with a `Direction` of `Credit` or `Debit`), currency,
dates, counterparty, description and `EntryReference`. The `Source*` columns (`SourceAccountId`, `SourcePageOrder`,
`SourceIndex`) point into the raw blob for audit only: they are never sent to the analyser and never appear in a flag.
Duplicates across pages (the same `entry_reference` in an account, or identical content without one) are logged as
warnings during normalization and both rows are kept.

The raw provider data is stored only in blob storage: one write-once blob per analysis in the
`raw-provider-responses` container, named `<analysisId>.json`, so SQL stores no blob key. It holds the session response and every transaction
page, grouped by account in retrieval order, each embedded exactly as Enable Banking returned it. The SQL row in
`AnalysisInputs` records the provider, session ID and retrieval time. The blob is written before the
row, and deleted again if the row cannot be written. If the process stops between the two writes, the blob is left
without a row; a background cleanup in the API deletes such orphans one minute after startup and then every
24 hours, once they are older than an hour (`RawDataOrphanCleanup` in `appsettings.json`). Each run logs how many
blobs it checked and deleted.

To confirm the stored input for a run, query the local database (for example from Rider, on `localhost,1433`):

```sql
SELECT AnalysisId, ProviderSessionId, RetrievedAtUtc
FROM AnalysisInputs
WHERE AnalysisId = '<analysisId from GET /api/analyses>';
```

Then open the blob with Azure Storage Explorer or Rider's Azure plugin, connected to the local emulator.

### Errors

The callback answers every failure with a page for the applicant, and with a status code for monitoring. Pages never
contain provider bodies, database messages or the analyser's error text; the log line for each failure carries the
`analysisId` and whether the input was stored.

| Failure | Status | Page |
|---|---|---|
| Unknown, expired or already used `state` (also a reload of the page) | 400 | Link no longer valid |
| Consent cancelled or not completed at the bank | 400 | Nothing was shared |
| Enable Banking rejected a request | 502 | Not received, with `analysisId` as reference |
| The input could not be stored | 503 | Not received, with `analysisId` as reference |
| The stored input could not be read back for analysis | 503 | Received |
| The stored input could not be normalized (malformed provider data) | 502 | Received |
| The normalized transactions could not be stored | 503 | Received |
| The analyser is unreachable | 503 | Received |
| The analyser did not answer within `AnalysisService:TimeoutSeconds` | 504 | Received |
| The analyser rejected the input or failed | 502 | Received |

Once the input is stored, the applicant's part is done, so the page confirms it even if a later step failed. The raw
data is then in the database under `analysisId`, but nothing re-runs the analysis for it yet.

## Analysis contract (.NET ↔ Java gRPC)

The API requests transaction analysis from `CreditInsight.Analyser` over gRPC. Both sides generate their code from
one shared contract that neither project owns:

```
proto/creditinsight/analysis/v1/analysis.proto   (package creditinsight.analysis.v1)
```

| | .NET (client) | Java (server) |
|---|---|---|
| Code generation | `Grpc.Tools` in `CreditInsight.Infrastructure`, on every `dotnet build` | `protobuf-maven-plugin`, on `./mvnw verify` |
| Generated code | `obj/`, namespace `CreditInsight.Analysis.V1` | `target/generated-sources/protobuf` |
| Entry point | `ITransactionAnalysisClient` (Application) | `TransactionAnalysisGrpcService` |

The API normalizes the provider data itself and sends the analyser typed `Transaction` messages only: a stable
`transaction_id`, account, absolute `amount_minor`, currency, `direction`, optional dates, counterparty and
`entry_reference`, and the description lines. The request carries no provider name, session JSON, raw page or page
position, and flags refer to transactions by `transaction_id`. The analyser contains no provider-specific parsing.
The fields this replaced are `reserved` in the `.proto`, following the versioning rules in its header.

Generated code is not committed: edit the `.proto` file and rebuild both projects. When a message is removed, run
`./mvnw clean verify`, because the Java build does not delete stale generated classes. The Protobuf types stay in
`CreditInsight.Infrastructure`; `AnalysisContractMapper` converts between them and the Application models.

The API reaches the analyser through the `AnalysisService` section of `appsettings.json`:

| Setting | Default | |
|---|---|---|
| `AnalysisService:Address` | `http://localhost:9090` | The analyser's gRPC port (`spring.grpc.server.port`) |
| `AnalysisService:TimeoutSeconds` | `60` | Deadline for one analysis call (1–300) |

### Changing the contract
The versioning rules are at the top of `analysis.proto`. In short: changes within `v1` are additive only, removed
field numbers and names are `reserved`, and a breaking change goes in a new `v2` package and folder. Every contract
change is reviewed by both the .NET and the Java owner, and both projects must build and pass their tests before merge.

### Smoke test (.NET → Java)
`AnalyserSmokeTests` sends normalized synthetic Enable Banking transactions through the API's real gRPC client.
It checks that flags and merchant labels refer to the correct transaction IDs and that unknown MCCs stay unknown.
From the repository root, run these in separate terminals. The test only requires deterministic MCC lookup and runs
without Claude credentials.

```
cd CreditInsight.Counterparties && ./mvnw spring-boot:run  # terminal 1
cd CreditInsight.Analyser && ./mvnw spring-boot:run     # terminal 2
CREDITINSIGHT_ANALYSER_ADDRESS=http://localhost:9090 dotnet test --filter AnalyserSmokeTests   # terminal 3
```

To verify that totals and flags still work with the Counterparties service stopped, rerun with
`CREDITINSIGHT_EXPECT_COUNTERPARTIES_UNAVAILABLE=1`. In PowerShell, set the variables with `$env:NAME = "value"` before running the test.

## Working together
- Branch from `main`, open a PR, the other developer reviews. Don't push to `main` directly.
- Keep PRs small; rebase or merge `main` before opening.
