# Session note: Categorizer service proposal (2026-12-07)

Rationale behind the Confluence page **Categorizer service: architecture proposal** (page 1120469036, child of
the implementation plan 1101070388, status *Proposed*). The page holds the decisions; this note holds why they were
made and what was considered instead.

## Starting point

- The implementation plan put the merchant key in .NET, the cache in .NET's SQL database, and the Claude call in
  the Analyser. The cache ownership was an open question.
- This session added `merchant_category_code` end to end (normalizer, SQL column, analysis proto v1 field 12,
  Analyser model) and the `anthropic-java` SDK plus a `ClaudeConfiguration` bean to the Analyser, with the key passed
  from the AppHost parameter `anthropic-api-key` as `ANTHROPIC_API_KEY`.

## Reliable merchant category codes skip Claude

- A code is set when the merchant's card terminal is configured, so it is better data than a truncated descriptor.
- A category decided by a code is explainable ("the card network classified the merchant as 7995") and
  deterministic; a Claude label is neither to the same degree, and the output feeds a guarantee assessment.
- Broad codes (5999, 7399, 4829, 6051, 6012, 6540) say too little. 6051/4829 matter most: e-wallet and
  payment-processor top-ups are a common route for gambling money, and the plan already says processors are not
  gambling by default. These go to the AI provider as a hint.
- Codes are occasionally wrong (merchants miscoded to avoid card blocks), which is why a manual correction outranks
  the code table.
- Not yet known whether Danish banks fill the field through Enable Banking; the Mock ASPSP personas do not.

## Cache options considered

| Option | Verdict |
|---|---|
| A. .NET owns the cache, sends known categories, stores new labels | The plan's proposal. Grows the analysis contract both ways and puts merchant key logic in .NET. |
| B. Analyser gets its own store | Makes the Analyser stateful; second migration stack; corrections need an Analyser API. |
| C. Analyser writes a table in .NET's database | Rejected: two writers to one schema, unclear migration ownership. |
| D. In-memory or Redis in the Analyser | Lost on restart, or new infrastructure; no audit or corrections. |
| E. No cross-analysis cache | Simplest start, but the same merchant can get different labels across analyses. |

The first recommendation was A, reached through E. It changed when the user pointed out that CreditInsight is also a
student project focused on distributed systems: complexity for its own sake is still out, but a more interesting
design is welcome where each boundary has a real reason.

## Why a separate Categorizer service

- **Own domain.** Merchant categorization answers "what kind of business is this merchant", the same for every
  applicant. Analysis answers "what does this applicant's money show". Different language (merchant key, taxonomy
  version, label source, correction vs flags, totals, severity), different lifecycle (long-lived shared knowledge vs
  analyses frozen for audit), different reasons to change (taxonomy, provider, cost vs credit policy).
- **The line:** an answer that is the same for every applicant goes to the Categorizer; one that depends on the
  applicant's accounts, pattern or credit policy stays in the Analyser. Hence own-account transfers, private rent
  and fee texts stay in the Analyser, while the gambling operator list and public benefit payers move.
- **Budget role moved to the Analyser.** The categories page gives each category one budget role. Whether a
  category counts as income or fixed cost is a credit decision, not a fact about the merchant, so the mapping is the
  Analyser's, keyed by taxonomy version.
- **Operational reasons for a service, not just a module:** isolates an external dependency with rate limits,
  latency, outages and refusals; its data is shared across all analyses; it changes at a different pace. A module
  inside the Analyser would also be a valid design; the service split rests on these operational reasons plus the
  domain boundary.
- **Single point of contact with the AI provider.** The user values this most: another provider may replace Claude
  later. Hence a provider-neutral contract, a `MerchantLabeler` interface with a Claude implementation, the labeller
  recorded on every label, and the evaluation set as the gate for any provider or model change. It also gives one
  narrow place to review for the data processing agreement.
- **It removes A's drawbacks:** the merchant key logic lives in one place, and the analysis contract does not grow.

## Distributed-systems topics this gives the project

Each has a real need in the design: cache consistency (corrections override, taxonomy and labeller versions make rows
stale), partial failure and graceful degradation (`UNKNOWN` plus `CATEGORIZATION_INCOMPLETE`), idempotency and
concurrency control (two analyses labelling the same new merchant: one call at a time, upsert, first writer wins),
backpressure and rate limiting towards the provider, and later asynchronous labelling through a queue and the batch
interface together with CRED-11.

## Deliberately not done

- No separate service for the code table: it is a lookup inside the Categorizer.
- No Redis until measurements show the database cache is too slow.
- No message broker before analyses themselves are asynchronous (CRED-11 plan: SQL-backed queue first, with an
  interface for a broker).

## Code that does not fit yet

The `anthropic-java` dependency, `ClaudeConfiguration` and the AppHost's `ANTHROPIC_API_KEY` wiring sit in the
Analyser. Nothing calls Claude, so there is no runtime effect. The user chose to leave them and move them when the
Categorizer project is created, rather than revert now. The parameter, the user secret and the Key Vault secret keep
the name `anthropic-api-key`. In Key Vault it is a secret (not a key), named with single dashes: `--` would be read
as a configuration separator by .NET's Key Vault provider.

## Not decided in this session

Acceptance of the service split, its name (Categorizer or Merchant Catalog), the final reliable code table, and
broker vs SQL queue for asynchronous labelling: the open-questions table on the proposal page. Who owns the
Analyser (and so reviews categorization v1) was not established; it is not Casper.

## Rename to Counterparties (2026-12-11)

The service is now **Counterparties**: project `CreditInsight.Counterparties`, Java package
`com.creditinsight.counterparties`, proto package `creditinsight.counterparties.v1` with service `CounterpartyService`,
Aspire resource `counterparties`, environment variables `COUNTERPARTIES_*`, and the Analyser's client
`CounterpartiesClient`. In prose it is "the Counterparties service". The RPC keeps its verb: `CategorizeMerchants`.
The Confluence pages were renamed with it, including the proposal page (now *Counterparties service: architecture
proposal*), whose open "service name" question is marked decided. The 2026-12-10 meeting notes were left as recorded.

- **Why rename.** Categorizing happens in more than one place: the Analyser has its own `TransactionCategorizer`
  and `KeywordCategorizer`. "Categorizer" named an activity, not what the service owns, so it collided with those
  classes and invited any categorizing logic, including applicant-dependent rules that belong in the Analyser.
- **Convention used.** Name a service after the domain or data it is the authority for (a noun), keep verbs for
  operations (RPCs) and for stateless steps. The Analyser keeps its activity name for that reason.
- **Why Counterparties.** "Counterparty" is the banking term for the other side of a transaction, so it covers
  benefit payers and other senders of incoming money, which are not merchants. The service already holds the public
  benefit payers and the gambling operator list.
- **Alternatives.** Merchant Catalog (the first proposal) and Counterparty Catalog were judged too long; Merchant
  Catalog also leaves out benefit payers. Catalog was chosen first the same day and committed locally, then replaced
  by Counterparties before anything was pushed. CounterpartyProcessor was rejected: "processor"
  already means payment processor in this domain (MCC 4829/6051), it is as generic an activity name as
  "Categorizer", and it is no shorter.
- **What was not renamed.** The proto message names (`MerchantDescriptor`, `MerchantLabel`, `MerchantCategory`), the
  Visa MCC list inside the service (`visa-mcc-catalog.json`, "the Visa catalogue"), the dated session notes in
  `docs/`, and Analyser classes that categorize in-process.
