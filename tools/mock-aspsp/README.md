# Mock ASPSP test data

Synthetic bank data for Enable Banking's sandbox bank **Mock ASPSP**. With Mock ASPSP you choose the accounts and
transactions that come back through the real flow, so the Analyser can be tested against known patterns.

All persons, employers and landlords here are fictional. Merchants and gambling operators use real names as card
descriptors, because the Counterparties service has to recognize real merchants.

## Personas

### UC1-01: synthetic two-account budget fixture

`generate_uc1_fixture.py` uses the same Mock ASPSP format as the personas below. It creates a fictional salary,
rent, utility bill, groceries, restaurant purchase and a transfer between two accounts. Generate and upload it:

```
python3 tools/mock-aspsp/generate_uc1_fixture.py 2026-12-15 /tmp/creditinsight-uc1-realistic.json
```

Choose an end date within the configured 90-day retrieval window and authorize both accounts. The seven transactions
cover 25,000 DKK salary, 7,500 rent, 500 electricity, 2,000 groceries, 600 dining and a 1,000 transfer between the
accounts. Expected across both accounts: incoming 26,000 DKK, outgoing 11,600 DKK and net 14,400 DKK. The transfer
appears once in each direction and is excluded from the categorized budget. Expected budget: income 25,000 DKK,
fixed costs 8,000 DKK, variable spending 2,600 DKK, disposable 17,000 DKK and remaining 14,400 DKK.
These are expected results, not an end-to-end pass. Categorization status and any incomplete-categorization flag
depend on the service and AI configuration; run without AI for the deterministic baseline.

### Mikkel Sørensen: gambling

`generate_dk_gambling.py` → `mock-aspsp-dk-gambling.json`

Mikkel is 34 and works as a warehouse coordinator in Aarhus. His net salary is about 23,600 DKK, paid on the last
banking day of each month. Rent and other direct debits are always paid, and his daily spending is ordinary.
Gambling grows over six months:

| Period         | Pattern                                                                      |
|----------------|------------------------------------------------------------------------------|
| 4–6 months ago | A sports bet on some Saturdays (Bet365, 100–200 DKK)                         |
| 2–4 months ago | Bets on Fridays and Saturdays, casino starts (LeoVegas), a bet on payday     |
| Last ~70 days  | Several evenings a week, re-deposits in the same evening, several operators (LeoVegas, Mr Green via Trustly, Unibet), a binge on payday and the day after |

No single day looks extreme: deposits are 200–1,000 DKK. The pattern is what should trigger the gambling flag:

- The monthly 1,500 DKK transfer to savings stops once gambling picks up.
- From the heavy phase, 2,000 DKK transfers go from savings to the salary account in the weeks before payday.
- Takeaway and cash withdrawals increase.
- Winnings arrive as credits from the operators. They should be excluded from income and used in the net loss.
- Mr Green deposits go through Trustly, which tests that payment processors are not treated as gambling by default.
- Every gambling deposit has merchant category code `7995`.

For an end date of 2026-12-03, the last 90 days hold 91 deposits: 42,850 DKK staked, 16,000 DKK won and a net loss
of 26,850 DKK, which is 38% of salary.

Accounts:

| Account         | Type   | IBAN                 |
|-----------------|--------|----------------------|
| Lønkonto        | `CACC` | `DK3895700012457803` |
| Opsparingskonto | `SVGS` | `DK1695700012457811` |

### Sofie Nielsen: stable baseline

`generate_dk_baseline.py` → `mock-aspsp-dk-baseline.json`

Sofie is 29 and works as a nurse in Odense. Her net salary is about 25,000 DKK including a varying shift
supplement. Rent is about 30% of income, 5,000 DKK goes to savings every payday, and daily spending is ordinary. The
data also has one summer holiday abroad and a few small MobilePay credits from friends splitting bills, which
should not count as income. She should raise **no flags**: run her after every rule change to catch false
positives.

Last 90 days: spending is 64% of income, and there is no gambling and no overdraft.

| Account         | Type   | IBAN                 | Ref code |
|-----------------|--------|----------------------|----------|
| Lønkonto        | `CACC` | `DK6895700031884520` | `SL`     |
| Opsparingskonto | `SVGS` | `DK6795700031884538` | `SO`     |

### Mette Andersen: recreational gambling, low severity

`generate_dk_light_gambling.py` → `mock-aspsp-dk-light-gambling.json`

Mette is 41 and works as a pedagogue in Vejle; she is a single mother. Her income is a salary of 23,940 DKK plus the
quarterly child benefit (Børne- og ungeydelse) from Udbetaling Danmark. She has a Danske Spil lotto subscription, a
50–200 DKK Bet365 bet on about half of the weekends (one deposit each time), and a scratch card most months. That is
about 400 DKK a month, with no growth, no re-deposits and no transfers from savings. She is the counterpart to Mikkel:
the gambling flag should be raised at **low** severity only, which shows where the medium threshold sits. Any
gambling raises the flag, as the Confluence flag definition says.

Last 90 days: 1,068 DKK staked (1.4% of income), 260 DKK won, and spending is 83% of income.

| Account         | Type   | IBAN                 | Ref code |
|-----------------|--------|----------------------|----------|
| Lønkonto        | `CACC` | `DK2295700047201163` | `ML`     |
| Opsparingskonto | `SVGS` | `DK9795700047201171` | `MO`     |

### Henrik Madsen: overspending without gambling

`generate_dk_overspending.py` → `mock-aspsp-dk-overspending.json`

Henrik is 31 and works as a sales consultant in Copenhagen. His salary is about 28,000–32,000 DKK with a varying
commission. Rent is about a third of income, and he has eight streaming and other subscriptions, takeaway most days,
nights out every weekend, online shopping and two Klarna instalment plans. He has no savings account. His
spending exceeds his income, so he uses his 15,000 DKK overdraft before every payday; a few card payments are declined
at the limit and do not appear in the data. Overdraft interest is charged at quarter end. Should raise
`SPENDING_EXCEEDS_INCOME` and unusual spending, and **never** the gambling flag. His fixed costs alone stay below his
income, so `NEGATIVE_DISPOSABLE` is not raised.

He also pays for adult content, as a talking point on the ethics of data sharing. It grows over the six months:
OnlyFans creator subscriptions (one, then two, then three), OnlyFans tips and pay-per-view on some evenings, live
cam tokens billed under a discreet, fictional descriptor (`DGB*VELVETPAY LIMASSOL CY`), and a Sinful.dk order after
most paydays. Everything except Sinful carries MCC `5967` (Adult Content and Services). Sinful carries `5999`, as a
webshop for physical goods would. Foreign charges are in USD plus 25% VAT. Data about a person's sex life is a
GDPR Art. 9 special category: the MCC reveals it even where the descriptor is discreet, and in the `no-mcc` variant
the merchant names still give most of it away. `5967` and `5999` have no internal merchant label, so these
transactions go to Claude. No flag uses them. To keep his totals about the same, the adult content replaces part of
his eating out and online shopping.

Last 90 days: spending is 107% of income, 33 adult transactions come to about 8,100 DKK, and the lowest balance is
about −10,900 DKK.

| Account  | Type   | IBAN                 | Ref code | Overdraft limit |
|----------|--------|----------------------|----------|-----------------|
| Lønkonto | `CACC` | `DK3795700058830417` | `HL`     | 15,000 DKK      |

## Generate

The API fetches only the last 90 days (`TransactionLookbackDays`). Transactions are therefore dated relative to an end
date, and the files must be regenerated and uploaded again when they age. The output is deterministic for a given
end date.

```
python tools/mock-aspsp/generate_dk_gambling.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
python tools/mock-aspsp/generate_dk_baseline.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
python tools/mock-aspsp/generate_dk_light_gambling.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
python tools/mock-aspsp/generate_dk_overspending.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
```

Without arguments, the end date is today and the file is written next to the script. Each script prints the
figures for the last 90 days and per month. The generated JSON is not committed, because it goes out of date.

Each generator also accepts `--mcc-variant`:

| Variant | Treatment of transactions originally carrying an MCC |
|---|---|
| `original` | Keep their original MCCs. This is the default. |
| `mapped` | Keep the original MCCs. The current personas have no unmapped codes that can be safely replaced with a more specific existing merchant label. |
| `no-mcc` | Omit the MCC field, allowing merchant-text fallback. |
| `unmapped` | Use `6012`, a Visa catalogue entry without an internal merchant label. |
| `unknown` | Use `0000`, which is not listed in the pinned Visa catalogue. |

`6012` describes financial institutions and is deliberately artificial for these transactions. `0000` is an
artificial unlisted code. These variants test handling of MCC evidence and do not represent realistic bank
classification. Transactions that originally have no MCC, such as transfers, remain unchanged. The mapped variant
retains codes without an internal mapping rather than assigning a misleading label.

For example, from the repository root:

```sh
python3 tools/mock-aspsp/generate_dk_gambling.py 2026-12-03 --mcc-variant no-mcc
python3 tools/mock-aspsp/generate_dk_gambling.py 2026-12-03 --mcc-variant unmapped
```

Non-original variants add the variant name to the default filename (an explicit output path is used as supplied) and
to the holder and account names, so the Mock ASPSP consent page shows, for example, `Mikkel Sørensen [no-mcc]` and
`Lønkonto [no-mcc]`. The original stays untagged. No analysis rule uses these names, so the tag does not change the
flags; where CreditInsight shows the account holder name, the tag shows which variant an analysis used. Using the
same persona and end date keeps the IBANs, transactions, references and balances identical across variants apart
from the MCC fields. Upload and analyse one variant at a time, then compare the transaction's merchant label, source
and explanation, as well as unknown results, categorisation status and analysis flags.
AI output can vary between runs. AI fallback must be enabled and configured as described in the
[Counterparties README](../../CreditInsight.Counterparties/README.md).

Run `python3 tools/mock-aspsp/test_mcc_variants.py` from the repository root to verify the generated variants and
the pinned catalogue assumptions without contacting Enable Banking or Claude.

Sofie, Mette and Henrik share `mockbank.py` (accounts, salary dates, booking with declined card payments, rendering).
Mikkel's script predates it and is self-contained, so his file stays the same. A new persona is a short script on
top of `mockbank.py`: give each account a two-letter ref code that is not used yet.

## Upload

Mock data lives in the Enable Banking control panel, not in this repository. Each developer uploads it to the
control panel of their own sandbox application (see "Enable Banking sandbox POC" in the root README).

1. In the control panel, open **Mock ASPSP**.
2. Under **Accounts**, delete earlier copies of the persona so the consent page does not show duplicates.
3. Drop the JSON file into **Upload accounts data**.

Do not use the **Add a new account** form. It creates an account without transactions.

Upload only synthetic data. Enable Banking keeps uploaded data until it is removed.

## Run the flow

With the AppHost running, open:

```
https://localhost:7118/api/open-banking/authorizations?country=DK&aspspName=Mock%20ASPSP
```

On the Mock ASPSP consent page, select both accounts. The callback then fetches, normalizes and analyses them as for a
real bank.

## Inspect the transactions

The generators put a code for the account in every `EntryReference`:

- Mikkel: `yymmdd` + `M` (Lønkonto) or `S` (Opsparingskonto) + five digits.
- The other personas: `yymmdd` + the two-letter ref code from the tables above + five digits, for example
  `261130HL00377`.

This query shows Mikkel's Lønkonto from one analysis. Change both `M`s to `S` for his savings account:

```sql
SELECT t.*
FROM dbo.Transactions t
WHERE t.AccountId = (
        SELECT TOP 1 AccountId
        FROM dbo.Transactions
        WHERE EntryReference LIKE '[0-9][0-9][0-9][0-9][0-9][0-9]M[0-9][0-9][0-9][0-9][0-9]'
    )
  AND t.AnalysisId = (
        SELECT TOP 1 AnalysisId
        FROM dbo.Transactions
        WHERE EntryReference LIKE '[0-9][0-9][0-9][0-9][0-9][0-9]M[0-9][0-9][0-9][0-9][0-9]'
        ORDER BY AnalysisId
    )
ORDER BY t.BookingDate, t.EntryReference;
```

For the other personas, use the ref code in place of the single letter; for example, Henrik's Lønkonto is
`'[0-9][0-9][0-9][0-9][0-9][0-9]HL[0-9][0-9][0-9][0-9][0-9]'` in both places.

## Format

Card payments and cash withdrawals carry a `merchant_category_code`, as a bank gives it for a card transaction.
Transfers, Betalingsservice debits, payouts and interest carry none, as at a real bank: the Counterparties service can only label
those once it recognizes merchants by name.

There is no published schema for the upload file. The format follows Enable Banking's own Danish sample
(`https://enablebanking.com/sample-data/DK-Danske_Bank-synthetic-1.json`): a top-level `accounts` array where each
account has `info`, `balances` and `transactions` in the shape of the Enable Banking API.
