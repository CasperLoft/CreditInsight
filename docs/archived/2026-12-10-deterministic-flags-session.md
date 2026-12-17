# Session note: deterministic flags on categories (2026-12-10)

CRED-37. The Confluence page "Transaction categories and analysis flags" holds the resulting definitions; this note
holds why they look the way they do.

## Categorizer seam before a categorization source

Where categories are produced is undecided (CRED-34: Analyser component, Categorizer service, or enrichment before
the Analyser). The rules depend only on `TransactionCategorizer`, which returns one `CategorizedTransaction` per input
transaction, in order. The coordinator rejects a categorizer that drops or reorders transactions, because a flag that
lists the wrong transaction IDs is worse than a failed analysis.

The first implementation returned `UNKNOWN` for everything. That made every category rule dead in a real run, so it
was replaced by `KeywordCategorizer`, a deliberately small prototype: operator names, inkasso, `LØN`, børne- og
ungeydelse. Whole-word matching (`(?<![\p{L}\p{N}])…(?![\p{L}\p{N}])`) keeps `comeon` out of `WELCOMEON`. Trustly
only matches through the operator name in its text (`TRUSTLY *MRGREEN.DK`), which gives the Confluence processor rule
for free. Salary detection exists only so the gambling share of income has a denominator.

## Order of flags

`DEBT_COLLECTION` came first: no thresholds, no open questions, and a single category match, so `UNKNOWN` handling is
trivial. Gambling came second because the Mock ASPSP personas were built for it.

## Gambling calibration

Metrics simulated over the last 90 days to 2026-12-03 before choosing thresholds:

| Persona | Share of income | Days/month | Days with ≥3 deposits | Trend |
|---|---|---|---|---|
| Mikkel | 60.5% | 13 | 15 | 2.2× |
| Mette | 1.4% | 3.4 | 0 | 1.6× |
| Sofie, Henrik | – | – | – | – |

- Gambling days are per month, not per period, so the threshold does not depend on the window length.
- The trend only raises an already Medium flag. Mette's trend is 1.6× on about 370 DKK a month; on its own it would
  push small, stable gambling to High. The real-flow run on 2026-12-10 (period from 11 September) gave Mikkel 1.8×
  instead of 2.2×: the trend moves with the window.
- Mette: the persona README said the flag should stay silent; Confluence raises Info for any gambling. Confluence won.
  The contract has no Info severity, so Info is Low.
- The explanation counts counterparties, not operators: Trustly is a processor.

## Income irregularity (not built)

`INCOME_IRREGULAR` compares monthly income with the median. A 90-day window counted from today contains two whole
calendar months; partial months hold either a whole salary or none, so a partial last month reads as "no income" for
every applicant. 30-day blocks counted back from the period end hold one end-of-month salary each, but a payday moved by
a weekend can cross a block boundary. Both were judged too imprecise. A pay-cycle approach (compare recurring income
payments by payer, and detect a missed payment from the gap since the last one) is the candidate to evaluate next.

No persona has irregular income; a job-loss persona (salary to dagpenge, about −35%) was proposed for the generator.

## Gotcha: `mvnw clean` under a running AppHost

The AppHost runs the Analyser with `spring-boot:run` from `target/classes`. Running `mvnw clean verify` while it runs
replaces the classes underneath the live process; lazily loaded classes then mix old and new code, and the API returns
502 "The analysis service failed". Restart the AppHost after building, or build without `clean`.

## Budget figures and budget flags (commit e6c604c)

- **Why a third flag beside Confluence's two.** By the Confluence definition (income − fixed), Henrik, the
  overspending persona, raised nothing: his fixed costs are about 41% of income. His problem is variable spending that
  pushes him into his overdraft every month. `SPENDING_EXCEEDS_INCOME` (income − fixed − variable < 0, Medium) catches
  him. His persona README said `NEGATIVE_DISPOSABLE`, which was wrong for his data and has been corrected.
- **One flag per currency.** The three are nested: negative disposable implies negative remaining. Raising all of them
  would say the same thing twice, so only the most severe is raised.
- **No flag without categorized income.** With the keyword categorizer, an income it misses (a salary without the word
  LØN) would make every budget look negative. Silence is the safer failure for a prototype.
- **Own-account transfer pairing.** Without it, Sofie's 5,000 DKK monthly transfer to savings counted as variable
  spending (36k instead of 21k). Pairing requires an `UNKNOWN` debit and credit, equal amount and currency, different
  account IDs, at most 3 days apart; nearest date wins, each transaction pairs once. It does not catch transfers to an
  own account that is not part of the consent.
- **A-kasse as INSURANCE.** The taxonomy already lists a-kasse under insurance; the non-goals forbid any category that
  reveals union membership, so "3F A-KASSE OG FAGFORENING" is INSURANCE, not SUBSCRIPTION.
- **Period totals, not months.** Same reason the income-month bucketing was rejected: calendar months in a 90-day window
  are partial. The cost is that a window with one more rent than salary skews the result by up to a month's amount.
  Recorded as an open question on Confluence.
- **Why 50% fixed-cost share.** Provisional. Mette, the persona with the tightest fixed costs, is at 49% and should not
  be flagged; nothing in the personas tests the high side, which `BudgetRulesTest` covers instead.
- **Overflow order.** `CurrencyTotals.calculate` must run before categorizing: it rejects overflowing input as
  `INVALID_ARGUMENT`. Running the budget first threw `ArithmeticException`, which gRPC reported as `UNKNOWN`.
- **Building .NET while the AppHost runs.** The running API locks its DLLs. `dotnet test --artifacts-path <scratch dir>`
  builds into a separate folder and avoids the lock.

## Cash withdrawals (2026-12-11)

- **MCC only.** ATM and counter withdrawals are card transactions, so the bank gives them an MCC (6011, 6010). The
  Categorizer labels both `CASH_DISBURSEMENT`; the Analyser maps a debit with that label to `CASH_WITHDRAWAL`. No
  description pattern: "KONTANTHÆVNING" varies by bank, and the MCC is already there. A `CASH_DISBURSEMENT` credit
  (a cash deposit) gets no category from the label.
- **Threshold from Danish data, not the personas.** Calibrating on personas the generator gave cash on purpose would
  just encode the generator. Danmarks Nationalbank: cash was 9% of payments and 7% of payment value in physical trade
  in 2025 (11% of payments in 2023, 23% in 2017); in 2023 it was below 8% of the value of payments in physical trade
  and between private persons. An applicant's spending also holds rent and bills, so the typical cash share of all
  spending is well below 7%. `CashSharePct` is 15%, about twice the national share. Mikkel withdraws about 7% of his
  debits in cash and does not raise it: by Danish standards that is not unusual.
- **Denominator.** Fixed costs plus variable spending from `Budgets`, so own-account transfers, refunds and winnings do
  not dilute the share. `UNKNOWN` debits do count, which makes the share conservative while categorization is thin.
- Sources: https://www.nationalbanken.dk/da/viden-og-nyheder/presse/arkiv/2026/danskerne-betaler-mere-digitalt-det-goer-offline-betalinger-endnu-vigtigere-som-beredskab-26-06-2026,
  https://www.nationalbanken.dk/media/zrqlxh3q/analysis-danish-households-opt-out-of-cash-payments.pdf

## Penalty fees (2026-12-11)

- **Fee words, not merchants.** rykker…, overtræk…, morarente…, returgebyr, afvisningsgebyr, "for sen betaling". Plain
  "gebyr" (kortgebyr) and "renter" (loan interest) are left out: they are not penalties.
- **Only debits without an MCC.** Fees are booked by the bank or the creditor, never paid by card, so a card purchase
  whose text happens to say "overtræk" (a sofa cover) is never a fee. Checked before the Betalingsservice patterns, so
  "BS RYKKERGEBYR NORLYS EL" is a penalty and not a utility bill.
- **Text, not bank transaction codes.** The ISO codes (`AccountManagement / Interest`) would be more reliable for
  overdraft interest, but they are not in the gRPC contract. Passing them through is a later step if the patterns miss
  too much.
- **Threshold from renteloven, not personas.** § 9 b allows a reminder fee for at most three reminders about one claim,
  10 days apart. `PenaltyFeeCount` 3 is a claim that went through the whole reminder process, or misses on several
  bills. Henrik has two "RENTER OVERTRÆK" in the window and does not raise it. Monthly overdraft interest over a 90-day
  window reaches 3 and does: being over the limit every month is worth a look.
- Sources: https://danskelove.dk/renteloven/9b, https://www.lovguiden.dk/praksisoversigt/penge-og-finansvaesen/rykkergebyrer-og-inkassoomkostninger

## PR #16 review (2026-12-11)

Casper's review asked for three changes beyond the currency fix:

- **Own-account transfers need transfer wording.** Equal amounts on two accounts within three days also fit an unrelated
  payment in and a purchase out, which hid the purchase from spending. Both sides must now be described as a transfer
  and have no MCC. An ambiguous pair stays `UNKNOWN`, so the debit counts as spending: the error goes toward raising a
  flag, not hiding one. No persona pair was lost.
- **`CATEGORIZATION_INCOMPLETE` instead of a fallback.** Mapping MCCs inside the Analyser when Counterparties is down would
  copy its MCC table and undo the CRED-34 boundary. The flag says which checks could be missing; severity Medium so it
  is not overlooked. It is raised in `GrpcTransactionAnalyser`, the only place that knows the categorization status.
- **Income may be incomplete.** `incomeMinor > 0` does not prove all income was recognized. Unrecognized (`UNKNOWN`)
  credits of 10% or more of recognized income now lower the budget flags to Low and stop the gambling share from
  raising the severity. 10% is provisional. Flags are lowered, not dropped, so the employee still sees the figures.
  Side effect: Mikkel's gambling payouts arrive by transfer and are unrecognized (about 19% of income), so his share no
  longer counts; he stays High on repeat-deposit days. Recognizing payouts by name in Counterparties would restore it.
