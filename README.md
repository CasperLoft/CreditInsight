# CreditInsight

.NET 10 API. Layers: `Domain` <- `Application` <- `Infrastructure`, hosted by `Api`.

## Prerequisites
- .NET SDK 10 (pinned in `global.json`)

## Local setup
Secrets are per developer and live in user-secrets, never in git.

```
dotnet user-secrets set "EnableBanking:ApplicationId" "<app id>" --project CreditInsight.Api
dotnet user-secrets set "EnableBanking:PrivateKeyPath" "<absolute path to your .pem>" --project CreditInsight.Api
dotnet run --project CreditInsight.Api
```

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

The endpoint redirects to Enable Banking. After the user finishes or cancels consent, Enable Banking returns to the callback. On success, the callback creates a provider session and displays the untouched session and transaction JSON for every authorized account from the preceding 90 days. The POC stores neither the consent nor the returned banking data.

If the provider returns transactions in multiple pages, the callback follows its continuation key and includes every raw page in `transactionPages`.

## Working together
- Branch from `main`, open a PR, the other developer reviews. Don't push to `main` directly.
- Keep PRs small; rebase or merge `main` before opening.
