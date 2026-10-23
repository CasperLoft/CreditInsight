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

The app refuses to start if `EnableBanking:ApplicationId` or the key is missing.

## Enable Banking JWT
`IEnableBankingJwtProvider.GetToken()` returns an RS256 JWT (`kid` = application ID, `iss=enablebanking.com`,
`aud=api.enablebanking.com`), cached until 5 minutes before expiry.

## Working together
- Branch from `main`, open a PR, the other developer reviews. Don't push to `main` directly.
- Keep PRs small; rebase or merge `main` before opening.
