# CreditInsight

.NET 10 API. Layers: `Domain` <- `Application` <- `Infrastructure`, hosted by `Api`.

The transaction analysis service is a separate Java 25 / Spring Boot gRPC service in
[`CreditInsight.Analyser`](CreditInsight.Analyser/README.md). Its build, test and run instructions are in that README.

## Prerequisites
- .NET SDK 10 (pinned in `global.json`)
- Docker Desktop (or another Aspire-supported OCI container runtime)

## Local setup
Secrets are per developer and live in user-secrets, never in git. The Aspire AppHost starts
the local Microsoft SQL Server container, applies local migrations, starts the API, and opens
the Aspire dashboard.

```
dotnet user-secrets set "Parameters:sql-password" "<a strong local SQL Server password>" --project CreditInsight.AppHost
dotnet user-secrets set "EnableBanking:ApplicationId" "<app id>" --project CreditInsight.Api
dotnet user-secrets set "EnableBanking:PrivateKeyPath" "<absolute path to your .pem>" --project CreditInsight.Api
dotnet run --project CreditInsight.AppHost
```

The AppHost provides `ConnectionStrings:CreditInsight` to the API. To run the API without
Aspire, configure that connection string with user-secrets or an environment variable instead.
Do not commit either the SQL password or a real connection string.

### Reset local data

The SQL Server data volume survives AppHost restarts. To remove all local POC data, stop the
AppHost and delete the Docker volume whose name ends in `-sql-data` (listed by `docker volume ls`).
This is destructive and cannot be undone.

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
3. Run the HTTPS profile, then open this URL in a browser (replace the bank with an ASPSP name valid for the selected country):

   ```
   https://localhost:7118/api/open-banking/authorizations?country=DK&aspspName=Nordea
   ```

The endpoint redirects to Enable Banking. After the user finishes or cancels consent, Enable Banking returns to the callback. On success, the callback creates a provider session, persists an immutable analysis input, and displays the untouched session and raw provider response JSON for every authorized account from the preceding 90 days. The response includes `analysisId`, the durable identifier reserved for a future analysis-service handoff.

If the provider returns transaction data in multiple pages, the callback follows its continuation key and includes every raw provider response page in `rawProviderResponsePages`. A raw provider response page is one complete paginated HTTP response, not an individual bank transaction. The POC stores these JSON payloads without alteration and does not log them.

## Working together
- Branch from `main`, open a PR, the other developer reviews. Don't push to `main` directly.
- Keep PRs small; rebase or merge `main` before opening.
