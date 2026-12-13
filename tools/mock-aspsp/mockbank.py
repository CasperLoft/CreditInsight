"""Shared helpers for the Mock ASPSP persona generators.

A persona script creates a Bank, declares accounts, adds income, bills and spending as events, then calls simulate(),
write() and summary(). simulate() books events in date order and declines card payments the account cannot cover,
as a real card would be declined. Bills (essential=True) are always booked.
"""

import json
import argparse
import random
import uuid
from collections import defaultdict
from datetime import date, timedelta
from pathlib import Path

CODES = {
    "card": ("CustomerCardTransactions", "CreditCardPayment"),
    "atm": ("CustomerCardTransactions", "CashWithdrawal"),
    "direct_debit": ("IssuedDirectDebits", "DirectDebitPayment"),
    "transfer": ("ReceivedCreditTransfers", "DomesticCreditTransfer"),
    "fee": ("AccountManagement", "Interest"),
}


def args(script_file: str, default_output: str):
    """Read the original positional arguments and an optional MCC variant."""
    parser = argparse.ArgumentParser(description="Generate a Mock ASPSP persona.")
    parser.add_argument("end_date", nargs="?", type=date.fromisoformat, default=date.today())
    parser.add_argument("output_path", nargs="?", type=Path)
    parser.add_argument("--mcc-variant", choices=("original", "mapped", "no-mcc", "unmapped", "unknown"),
                        default="original")
    options = parser.parse_args()
    default_path = Path(script_file).with_name(default_output)
    if options.mcc_variant != "original":
        default_path = default_path.with_name(f"{default_path.stem}-{options.mcc_variant}{default_path.suffix}")
    return options.end_date, options.output_path or default_path, options.mcc_variant


def variant_label(text: str, variant: str) -> str:
    """The text shown on the Mock ASPSP consent page, tagged with the variant unless it is the original."""
    return text if variant == "original" else f"{text} [{variant}]"


def apply_mcc_variant(accounts, variant):
    """
    Change only rendered MCCs, after transactions and balances have been simulated, and tag the holder and account
    names with the variant so the variants can be told apart on the consent page. No analysis rule uses those names,
    so the tag does not change the flags.
    """
    for account in accounts:
        info = account["info"]
        for field in ("name", "product", "details"):
            if info.get(field):
                info[field] = variant_label(info[field], variant)
    if variant in ("original", "mapped"):
        return
    for account in accounts:
        for transaction in account["transactions"]:
            if transaction.get("merchant_category_code") is None:
                continue
            if variant == "no-mcc":
                transaction.pop("merchant_category_code")
            else:
                transaction["merchant_category_code"] = "6012" if variant == "unmapped" else "0000"


def iban(reg: str, account: str) -> str:
    bban = reg + account.zfill(10)
    numeric = int("".join(str(int(c, 36)) for c in bban + "DK00"))
    return f"DK{98 - numeric % 97:02d}{bban}"


def last_banking_day(year: int, month: int) -> date:
    d = date(year + month // 12, month % 12 + 1, 1) - timedelta(days=1)
    while d.weekday() >= 5:
        d -= timedelta(days=1)
    return d


def next_banking_day(d: date) -> date:
    while d.weekday() >= 5:
        d += timedelta(days=1)
    return d


class Bank:
    def __init__(self, holder: str, end: date, seed: int, days: int = 182):
        self.holder = holder
        self.end = end
        self.start = end - timedelta(days=days)
        self.rng = random.Random(seed)
        self.accounts = {}
        self.events = []
        self.booked = defaultdict(list)
        self.balance = {}
        self.lowest = {}
        self.declined = 0

    # ------------------------------------------------------------ setup
    def account(self, key, ref_code, reg, number, product, cash_type, opening, credit_limit=0.0):
        """ref_code: two letters in every entry_reference of this account, so its rows can be found in SQL."""
        self.accounts[key] = dict(ref_code=ref_code, reg=reg, no=number, product=product, type=cash_type,
                                  opening=opening, credit_limit=credit_limit)

    def days(self):
        d = self.start + timedelta(days=1)
        while d <= self.end:
            yield d
            d += timedelta(days=1)

    def months(self):
        y, m = self.start.year, self.start.month
        while date(y, m, 1) <= self.end:
            yield y, m
            y, m = (y + 1, 1) if m == 12 else (y, m + 1)

    def paydays(self):
        return [d for y, m in self.months() if self.start < (d := last_banking_day(y, m)) <= self.end]

    def days_before_end(self, d: date) -> int:
        return (self.end - d).days

    def add(self, d, account, kind, amount, text, counterparty=None, mcc=None, code="card", order=5,
            essential=False, tag=None):
        if self.start < d <= self.end:
            self.events.append(dict(date=d, order=order, account=account, kind=kind, amount=round(amount, 2),
                                    text=text, counterparty=counterparty or text, mcc=mcc, code=code,
                                    essential=essential, tag=tag))

    def transfer(self, d, source, target, amount, order=1):
        """Own-account transfer, booked on both accounts or not at all."""
        if self.start < d <= self.end:
            self.events.append(dict(date=d, order=order, account=source, target=target, kind="XFER",
                                    amount=round(amount, 2)))

    # ------------------------------------------------------------ booking
    def _book(self, account, e):
        self.balance[account] += e["amount"] if e["kind"] == "CRDT" else -e["amount"]
        self.lowest[account] = min(self.lowest[account], self.balance[account])
        self.booked[account].append(e)

    def simulate(self):
        self.balance = {k: a["opening"] for k, a in self.accounts.items()}
        self.lowest = dict(self.balance)
        for e in sorted(self.events, key=lambda e: (e["date"], e["order"])):
            source = e["account"]
            floor = -self.accounts[source]["credit_limit"]
            if e["kind"] == "XFER":
                if self.balance[source] - e["amount"] < floor:
                    continue
                target = e["target"]
                common = dict(date=e["date"], order=e["order"], amount=e["amount"], counterparty=self.holder,
                              mcc=None, code="transfer", essential=True, tag="own_transfer")
                self._book(source, dict(common, kind="DBIT",
                                        text=f"Overført til {self.accounts[target]['product']}"))
                self._book(target, dict(common, kind="CRDT",
                                        text=f"Overført fra {self.accounts[source]['product']}"))
                continue
            if e["kind"] == "DBIT" and not e["essential"] and self.balance[source] - e["amount"] < floor:
                self.declined += 1
                continue
            self._book(source, e)

    # ------------------------------------------------------------ output
    def _render(self, account, e, index):
        code, sub = CODES[e["code"]]
        if e["kind"] == "DBIT" and e["code"] == "transfer":
            code, sub = "IssuedCreditTransfers", "DomesticCreditTransfer"
        party = {"name": e["counterparty"], "postal_address": None, "organisation_id": None, "private_id": None}
        return {
            "entry_reference": f"{e['date']:%y%m%d}{self.accounts[account]['ref_code']}{index:05d}",
            "merchant_category_code": e["mcc"],
            "transaction_amount": {"currency": "DKK", "amount": f"{e['amount']:.2f}"},
            "creditor": party if e["kind"] == "DBIT" else None,
            "creditor_account": None,
            "debtor": party if e["kind"] == "CRDT" else None,
            "debtor_account": None,
            "bank_transaction_code": {"description": None, "code": code, "sub_code": sub},
            "credit_debit_indicator": e["kind"],
            "status": "BOOK",
            "booking_date": e["date"].isoformat(),
            "value_date": e["date"].isoformat(),
            "transaction_date": None,
            "balance_after_transaction": None,
            "reference_number": None,
            "remittance_information": [e["text"]],
        }

    def _balances(self, key):
        booked = self.balance[key]
        available = booked + self.accounts[key]["credit_limit"]
        return [
            {"name": "Booked balance", "balance_amount": {"currency": "DKK", "amount": f"{booked:.2f}"},
             "balance_type": "CLBD", "reference_date": self.end.isoformat(), "last_change_date_time": None,
             "last_committed_transaction": None},
            {"name": "Available balance", "balance_amount": {"currency": "DKK", "amount": f"{available:.2f}"},
             "balance_type": "ITAV", "reference_date": self.end.isoformat(), "last_change_date_time": None,
             "last_committed_transaction": None},
        ]

    def write(self, out: Path, mcc_variant="original"):
        accounts = []
        for key, a in self.accounts.items():
            bban = a["reg"] + a["no"]
            account_iban = iban(a["reg"], a["no"])
            limit = a["credit_limit"]
            accounts.append({
                "info": {
                    "credit_limit": {"currency": "DKK", "amount": f"{limit:.2f}"} if limit else None,
                    "all_account_ids": [{"scheme_name": "BBAN", "identification": bban, "issuer": None},
                                        {"scheme_name": "IBAN", "identification": account_iban, "issuer": None}],
                    "account_servicer": None,
                    "currency": "DKK",
                    "psu_status": "Account Holder",
                    "linked_account": None,
                    "cash_account_type": a["type"],
                    "usage": "PRIV",
                    "product": a["product"],
                    "name": self.holder,
                    "details": a["product"],
                    "resource_id": str(uuid.UUID(int=self.rng.getrandbits(128), version=4)),
                    "account_id": {"other": {"scheme_name": "BBAN", "issuer": None, "identification": bban},
                                   "iban": account_iban},
                },
                "balances": self._balances(key),
                "transactions": [self._render(key, e, i) for i, e in enumerate(self.booked[key])],
            })
        apply_mcc_variant(accounts, mcc_variant)
        out.write_text(json.dumps({"accounts": accounts}, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"Wrote {out} ({self.start + timedelta(days=1)} .. {self.end})")

    def summary(self, main):
        for key, a in self.accounts.items():
            print(f"{a['product']} ({a['ref_code']}, {iban(a['reg'], a['no'])}): {len(self.booked[key])} transactions, "
                  f"closing {self.balance[key]:,.2f}, lowest {self.lowest[key]:,.2f}")
        print(f"Declined card payments (not in the file): {self.declined}")
        rows = [e for e in self.booked[main] if self.days_before_end(e["date"]) < 90]

        def total(predicate):
            return sum(e["amount"] for e in rows if predicate(e))

        income = total(lambda e: e["tag"] == "income")
        spent = total(lambda e: e["kind"] == "DBIT" and e["tag"] != "own_transfer")
        stakes = total(lambda e: e["tag"] == "gambling")
        wins = total(lambda e: e["tag"] == "winnings")
        saved = total(lambda e: e["kind"] == "DBIT" and e["tag"] == "own_transfer")
        print(f"Last 90 days on {self.accounts[main]['product']}: income {income:,.0f}, spending {spent:,.0f} "
              f"({spent / income:.0%}), saved {saved:,.0f}, gambling stakes {stakes:,.0f} ({stakes / income:.1%}), "
              f"winnings {wins:,.0f}")
        by_month = defaultdict(lambda: [0.0, 0.0, 0.0])
        for e in self.booked[main]:
            m = by_month[f"{e['date']:%Y-%m}"]
            if e["tag"] == "income":
                m[0] += e["amount"]
            elif e["kind"] == "DBIT" and e["tag"] != "own_transfer":
                m[1] += e["amount"]
            if e["tag"] == "gambling":
                m[2] += e["amount"]
        for k in sorted(by_month):
            i, s, g = by_month[k]
            print(f"  {k}: income {i:>9,.0f}  spending {s:>9,.0f}  gambling {g:>7,.0f}")
