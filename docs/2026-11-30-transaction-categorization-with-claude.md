# Session note: transaction categorization with Claude (2026-11-30)

Rationale behind two Confluence pages written in this session (Trainees › SEP3 › Docs, both *Proposed*):

- **Transaction categorization with Claude: implementation plan** (page 1101070388)
- **Transaction categories and analysis flags** (page 1102643209)

The pages hold the decisions. This note holds why they were made, what was considered instead, and where the
input came from.

## Starting point

- `CurrencyTotal.discretionaryMinor` was a placeholder: "fixed expenses are not yet categorized, so for now it is
  the net cash flow". Categorization is what turns it into a real disposable amount.
- The Analyser had one rule (`PossibleAccountTransferRule`) and a stateless `AnalysisCoordinator`.
- The project description (Projektidé, Foreslået løsning og MoSCoW) already required categories for income, fixed
  costs, consumption and internal transfers, explainable flags, decision support only, and a *Should have* for
  manual category change.

## Why Claude labels and code decides

- The output feeds Keyhole's guarantee assessment. Every flag must be reproducible and explainable from transactions
  and rules. A model that also set severity or decided would make results non-deterministic and hard to defend.
- Keeping totals and rules in Java keeps `AnalysisCoordinator` testable with a fake categorizer, and no test needs
  the API.
- An LLM is good at the long tail of cryptic Danish card descriptors and processor names, which a fixed list cannot
  cover. Deterministic rules cover the high-certainty cases (own-account transfers, licensed gambling operators,
  fee texts), so Claude handles the rest.
- Credit-type assessments are likely high-risk under the EU AI Act. Labelling-only with human review is the safer
  shape. Whether a rental guarantee falls under "creditworthiness assessment" was not settled, so it is an open
  question on the plan page.

## Why categorize merchants, not transactions

- A year of transactions has a few hundred rows but typically 50–80 distinct merchants. Deduplicating by a
  normalized merchant key cuts API calls by an order of magnitude.
- The same merchant always gets the same category, both across analyses and inside one analysis.
- A cache keyed by merchant fills up quickly, so steady-state cost and latency approach zero.
- Manual corrections apply to the merchant, so one fix helps every future analysis.
- Trade-off accepted: context-dependent cases (for example a person-to-person transfer that is actually rent) are
  not resolved by merchant. The amount band and deterministic rules cover part of that; the rest goes to review.

## Why a closed, versioned taxonomy

- Structured output with an enum stops the model from inventing labels and makes results comparable over time.
- `UNKNOWN` is always valid, so the model is not pushed to guess.
- Every category has one budget role (Income, Fixed, Variable, Excluded), so totals need no per-category logic.
- `taxonomy_version` on cache rows and stored results keeps old analyses interpretable after the list changes.

## Specific category and flag choices

- **Unknown credits are excluded from income.** The most damaging error is overstating income (transfers, loan
  payouts or winnings counted as income). Being conservative on unknown credits is cheaper than the alternative.
- **Gambling winnings are their own category and excluded from income.** Winnings inflate income if lumped in with
  "other income", and they are needed to compute net loss.
- **Two gambling categories rather than one flag on raw text** so that totals, net loss and the flag all come from
  the same labels.
- **Payment processors (Trustly, Skrill, Paysafe) are not gambling by default.** They serve many merchant types;
  labelling them gambling would raise false flags.
- **Flag thresholds are named config with no values yet.** Values are a credit-policy decision for Keyhole, not an
  engineering one. The UK Gambling Commission figures (£1,000/24h, £2,000/90 days) are kept as a reference only.
- **`HIGH_FIXED_COST_RATIO` and `NEGATIVE_DISPOSABLE`** were added because the use case is a rental guarantee:
  whether the applicant can carry fixed costs matters more than spending patterns.
- **The gambling flag describes spending and does not assess addiction.** Gambling data can reveal health
  information, so it is treated as sensitive (access control is an open question).

## Where the cache lives

- Considered: (a) .NET owns the cache in SQL and sends known categories in the request; (b) the Analyser gets its
  own store.
- Proposed (a): SQL and the audit trail already live in .NET, and the Analyser stays stateless. The Analyser
  returns new labels in the result for .NET to store.
- Not yet agreed with Casper; open question on the plan page.

## Claude call choices

- **Java SDK in the Analyser** rather than in .NET: categorization sits next to the rules that consume it.
- **Model:** started on Claude Opus 5.5 (the default). This is a narrow classification task, so Sonnet 5.5 or Haiku
  5.5 may be good enough; the choice is left to the evaluation rather than assumed.
- **Low effort, prompt-cached system prompt, batches of ~50 keys**: classification gains little from deep
  reasoning; the taxonomy prompt is identical across calls.
- **Message Batches API** halves cost if analyses can be asynchronous; depends on whether the analysis runs inside
  the request (open question).
- **Failure → `UNKNOWN` + `CATEGORIZATION_INCOMPLETE`** so an outage or refusal never fails an analysis.

## Data sent to Claude

- Only the merchant key, direction and an amount band. Exact amounts, dates, account IDs and applicant identifiers
  are not needed to categorize a merchant.
- The amount band was included because it helps separate rent and loans from small purchases at ambiguous
  counterparties. It could be dropped if the DPA review prefers less data.
- Person names in P2P remittance text are replaced with `[PERSON]` before sending.
- Only sandbox and synthetic data until a DPA and retention terms with Anthropic are in place.

## Market input

Used for a sense of what is normally flagged, not copied:

- **Subaio** (developer.subaio.com, Fintech Bridges web 2.0.0): the SDK docs only describe embedding views; the only
  enums are view status and message types. No categories or flags are public. Their product focus is subscriptions.
- **Monthio** (Keyhole's current analysis partner; monthio.com/risks-insights, /categorisation): marketing pages
  name flags for gambling, cash withdrawals, unusual spending and irregular loan repayments, an income-type
  distinction (salary, student grants, unemployment benefits), an income variation check against declared and
  public data, and a "debt factor". No definitions, thresholds or category counts are published.
- **data.one**: advertises flags for gambling and loan stacking (became `MULTIPLE_LENDERS`).
- **UK Gambling Commission**: open banking modelling of gambling-spend thresholds.

## Not decided in this session

Everything in the two pages' open-questions tables: cache ownership, model and confidence threshold, accuracy bar,
DPA/retention, AI Act and GDPR classification, Enable Banking transaction codes/MCC, sync vs batch, threshold
values, declared-income source, and backoffice access to gambling data.
