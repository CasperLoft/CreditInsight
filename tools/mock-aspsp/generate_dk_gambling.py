"""Generate a synthetic Danish Mock ASPSP account file for Enable Banking's sandbox.

Persona: Mikkel Sørensen (fictional), 34, warehouse coordinator in Aarhus. Steady salary, rent always paid,
ordinary daily life. Online gambling escalates over six months: weekend sports bets become payday casino binges,
same-evening chains of re-deposits, new operators, a savings account drained by transfers, and money borrowed
from his mother. Nothing is extreme on a single day; the pattern is what should trip the gambling flag.

Transactions are dated relative to the end date, so the API's 90-day lookback always sees the heavy phase.
Regenerate before testing if the uploaded data has aged:

    python generate_dk_gambling.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]

Upload the output in the Enable Banking control panel under Mock ASPSP > Upload accounts data.
"""

import json
import random
import sys
import uuid
from collections import defaultdict
from datetime import date, timedelta
from pathlib import Path

END = date.fromisoformat(sys.argv[1]) if len(sys.argv) > 1 else date.today()
OUT = Path(sys.argv[2]) if len(sys.argv) > 2 else Path(__file__).with_name("mock-aspsp-dk-gambling.json")
DAYS = 182
START = END - timedelta(days=DAYS)
rng = random.Random(20261203)

MAIN, SAVINGS = "main", "savings"


def iban(reg: str, account: str) -> str:
    bban = reg + account.zfill(10)
    numeric = int("".join(str(int(c, 36)) for c in bban + "DK00"))
    return f"DK{98 - numeric % 97:02d}{bban}"


ACCOUNTS = {
    MAIN: {"reg": "9570", "no": "0012457803", "name": "Lønkonto", "type": "CACC", "opening": 6200.00},
    SAVINGS: {"reg": "9570", "no": "0012457811", "name": "Opsparingskonto", "type": "SVGS", "opening": 42000.00},
}


def days_before_end(d: date) -> int:
    return (END - d).days


def phase(d: date) -> int:
    """0 = recreational, 1 = rising, 2 = heavy (roughly the last 70 days)."""
    n = days_before_end(d)
    return 0 if n > 125 else 1 if n > 70 else 2


def last_banking_day(year: int, month: int) -> date:
    d = date(year + month // 12, month % 12 + 1, 1) - timedelta(days=1)
    while d.weekday() >= 5:
        d -= timedelta(days=1)
    return d


def next_banking_day(d: date) -> date:
    while d.weekday() >= 5:
        d += timedelta(days=1)
    return d


# ---------------------------------------------------------------- events
events = []  # (date, order, account, kind, amount, text, counterparty, mcc, code, essential)


def add(d, account, kind, amount, text, counterparty=None, mcc=None, code="card", essential=False, order=5):
    if START < d <= END:
        events.append(dict(date=d, order=order, account=account, kind=kind, amount=round(amount, 2), text=text,
                           counterparty=counterparty or text, mcc=mcc, code=code, essential=essential))


paydays = set()
month = date(START.year, START.month, 1)
while month <= END:
    y, m = month.year, month.month
    pay = last_banking_day(y, m)
    paydays.add(pay)
    add(pay, MAIN, "CRDT", rng.choice([23642.18, 23642.18, 24015.40, 24310.75]),
        "LØN NORDLYS LOGISTIK APS", "Nordlys Logistik ApS", code="transfer", order=0)
    first = next_banking_day(date(y, m, 1))
    for text, cp, amount in [
        ("BS HUSLEJE ØSTBO BOLIGFORENING", "Østbo Boligforening", 7850.00),
        ("BS NORLYS INTERNET", "Norlys", 299.00),
        ("BS TELMORE", "Telmore", 129.00),
        ("BS TRYG FORSIKRING", "Tryg Forsikring", 412.00),
        ("BS 3F A-KASSE OG FAGFORENING", "3F", 534.00),
        ("BS DANSKE SPIL LOTTO ABONNEMENT", "Danske Spil A/S", 156.00),
        ("BS ANDEL ENERGI", "Andel Energi", rng.choice([384.00, 412.50, 451.25, 498.00])),
    ]:
        add(first, MAIN, "DBIT", amount, text, cp, code="direct_debit", essential=True, order=1)
    for day, text, cp, amount, mcc in [
        (3, "FITNESS WORLD", "Fitness World", 249.00, "7997"),
        (7, "NETFLIX.COM", "Netflix", 129.00, "4899"),
        (12, "SPOTIFY", "Spotify", 109.00, "5815"),
        (2, "MIDTTRAFIK PENDLERKORT", "Midttrafik", 545.00, "4111"),
    ]:
        add(date(y, m, day), MAIN, "DBIT", amount, text, cp, mcc=mcc, essential=True, order=2)
    month = date(y + m // 12, m % 12 + 1, 1)

GROCERS = [("NETTO AARHUS N", "5411"), ("REMA 1000 TRØJBORG", "5411"), ("FØTEX AARHUS C", "5411"),
           ("LIDL RISSKOV", "5411"), ("COOP 365 AARHUS N", "5411")]
EATING = [("JUST EAT", "5814"), ("WOLT", "5814"), ("SUNSET BOULEVARD", "5814"), ("BAR SVINEBORG", "5813"),
          ("CAFE GUFFEN", "5812")]

d = START + timedelta(days=1)
while d <= END:
    p = phase(d)
    if rng.random() < 0.6:
        name, mcc = rng.choice(GROCERS)
        add(d, MAIN, "DBIT", rng.uniform(80, 480), name, mcc=mcc, essential=True)
    if rng.random() < (0.12, 0.18, 0.26)[p]:  # more takeaway as things slide
        name, mcc = rng.choice(EATING)
        add(d, MAIN, "DBIT", rng.uniform(95, 340), name, mcc=mcc)
    if rng.random() < 0.10:
        add(d, MAIN, "DBIT", rng.uniform(25, 90), "7-ELEVEN AARHUS ST", mcc="5499")
    if rng.random() < 0.05:
        friend = rng.choice(["Jonas Kristensen", "Sara Holm", "Anders Lund"])
        add(d, MAIN, "DBIT", rng.choice([50, 100, 150, 250]), f"MobilePay {friend}", friend, code="mobilepay")
    if rng.random() < (0.03, 0.05, 0.09)[p]:
        add(d, MAIN, "DBIT", rng.choice([500, 1000]), "KONTANTHÆVNING DANSKE BANK AARHUS N", "Danske Bank",
            mcc="6011", code="atm")
    if rng.random() < 0.06:
        add(d, MAIN, "DBIT", rng.uniform(150, 900), rng.choice(["MATAS", "H&M", "ELGIGANTEN", "BILKA"]),
            mcc="5311")
    d += timedelta(days=1)

# ---------------------------------------------------------------- gambling
OPERATORS = {
    "bet365": ("BET365 GIBRALTAR", "Hillside (Sports) GP Ltd", "BET365 UDBETALING"),
    "danskespil": ("DANSKE SPIL ONLINE", "Danske Spil A/S", "DANSKE SPIL GEVINST"),
    "leovegas": ("LEOVEGAS.DK MALTA", "LeoVegas Gaming plc", "LEOVEGAS UDBETALING"),
    "mrgreen": ("TRUSTLY *MRGREEN.DK", "Trustly Group AB", "TRUSTLY MR GREEN UDBETALING"),
    "unibet": ("UNIBET.DK", "Trannel International Ltd", "UNIBET UDBETALING"),
}


def operators_for(p):
    return (["bet365", "danskespil"], ["bet365", "leovegas", "leovegas", "danskespil"],
            ["leovegas", "leovegas", "mrgreen", "unibet", "bet365"])[p]


# Gambling has its own random stream, so tuning everyday spending does not reshuffle it.
grng = random.Random(7)


def session(d, p, deposits, sizes):
    text, cp, payout_text = OPERATORS[grng.choice(operators_for(p))]
    staked = 0
    for _ in range(grng.randint(*deposits)):
        amount = grng.choice(sizes)
        add(d, MAIN, "DBIT", amount, text, cp, mcc="7995", code="card", order=6)
        staked += amount
    if grng.random() < 0.2:
        win = round(staked * grng.uniform(1.2, 2.2) / 50) * 50
        add(d + timedelta(days=grng.choice([0, 1, 2])), MAIN, "CRDT", win, payout_text, cp, code="transfer",
            order=4)


d = START + timedelta(days=1)
while d <= END:
    p = phase(d)
    weekday = d.weekday()  # 4 = Friday, 5 = Saturday
    payday_binge = p > 0 and any(0 <= (d - pd).days <= (0 if p == 1 else 1) for pd in paydays)
    if payday_binge:
        session(d, p, (2, 3) if p == 1 else (2, 4), [300, 500, 500, 1000])
    elif p == 0 and weekday == 5 and grng.random() < 0.6:
        session(d, p, (1, 1), [100, 150, 200])
    elif p == 1 and (weekday in (4, 5) and grng.random() < 0.7):
        session(d, p, (1, 2), [200, 200, 300, 500])
    elif p == 2:
        ramp = 1 - days_before_end(d) / 70  # 0 at the start of the heavy phase, 1 at the end
        if weekday in (4, 5) or (weekday < 4 and grng.random() < 0.10 + 0.30 * ramp):
            session(d, p, (1, 2 + round(2 * ramp)), [200, 300, 300, 500, 750])
    d += timedelta(days=1)

# ---------------------------------------------------------------- simulate balances
events.sort(key=lambda e: (e["date"], e["order"]))
balance = {k: v["opening"] for k, v in ACCOUNTS.items()}
booked = defaultdict(list)
borrowed_months = set()
saving_stopped = False


def book(e):
    sign = 1 if e["kind"] == "CRDT" else -1
    balance[e["account"]] += sign * e["amount"]
    booked[e["account"]].append(e)


def transfer_from_savings(d, needed):
    amount = min(balance[SAVINGS], max(2000, -(-needed // 1000) * 1000))
    if amount <= 0:
        return False
    book(dict(date=d, order=3, account=SAVINGS, kind="DBIT", amount=amount, text="Overført til Lønkonto",
              counterparty="Mikkel Sørensen", mcc=None, code="transfer"))
    book(dict(date=d, order=3, account=MAIN, kind="CRDT", amount=amount, text="Overført fra Opsparingskonto",
              counterparty="Mikkel Sørensen", mcc=None, code="transfer"))
    return True


for e in events:
    if e["account"] == MAIN and e["kind"] == "CRDT" and e["text"].startswith("LØN"):
        book(e)
        if phase(e["date"]) == 0:  # the monthly saving quietly stops once gambling picks up
            book(dict(date=e["date"], order=1, account=MAIN, kind="DBIT", amount=1500.00,
                      text="Overført til Opsparingskonto", counterparty="Mikkel Sørensen", mcc=None,
                      code="transfer"))
            book(dict(date=e["date"], order=1, account=SAVINGS, kind="CRDT", amount=1500.00,
                      text="Overført fra Lønkonto", counterparty="Mikkel Sørensen", mcc=None, code="transfer"))
        continue
    if e["kind"] == "DBIT" and balance[MAIN] - e["amount"] < 150:
        if not transfer_from_savings(e["date"], e["amount"] + 500):
            key = (e["date"].year, e["date"].month)
            if key not in borrowed_months and phase(e["date"]) == 2:
                borrowed_months.add(key)
                book(dict(date=e["date"], order=3, account=MAIN, kind="CRDT", amount=2000.00,
                          text="MobilePay Hanne Sørensen lån", counterparty="Hanne Sørensen", mcc=None,
                          code="mobilepay"))
            if balance[MAIN] - e["amount"] < 0:
                continue  # card declined: no booked transaction
    book(e)

# ---------------------------------------------------------------- render
CODES = {
    "card": ("CustomerCardTransactions", "CreditCardPayment"),
    "atm": ("CustomerCardTransactions", "CashWithdrawal"),
    "direct_debit": ("IssuedDirectDebits", "DirectDebitPayment"),
    "transfer": ("ReceivedCreditTransfers", "DomesticCreditTransfer"),
    "mobilepay": ("ReceivedCreditTransfers", "DomesticCreditTransfer"),
}


def render(account_key, e, index):
    code, sub = CODES[e["code"]]
    if e["kind"] == "DBIT" and e["code"] in ("transfer", "mobilepay"):
        code, sub = "IssuedCreditTransfers", "DomesticCreditTransfer"
    party = {"name": e["counterparty"], "postal_address": None, "organisation_id": None, "private_id": None}
    return {
        "entry_reference": f"{e['date']:%y%m%d}{account_key[0].upper()}{index:05d}",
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


def balances(amount):
    value = {"currency": "DKK", "amount": f"{amount:.2f}"}
    return [{"name": "Booked balance", "balance_amount": value, "balance_type": "CLBD",
             "reference_date": END.isoformat(), "last_change_date_time": None, "last_committed_transaction": None},
            {"name": "Available balance", "balance_amount": value, "balance_type": "ITAV",
             "reference_date": END.isoformat(), "last_change_date_time": None, "last_committed_transaction": None}]


accounts = []
for key, a in ACCOUNTS.items():
    account_iban = iban(a["reg"], a["no"])
    accounts.append({
        "info": {
            "credit_limit": None,
            "all_account_ids": [{"scheme_name": "BBAN", "identification": a["reg"] + a["no"], "issuer": None},
                                {"scheme_name": "IBAN", "identification": account_iban, "issuer": None}],
            "account_servicer": None,
            "currency": "DKK",
            "psu_status": "Account Holder",
            "linked_account": None,
            "cash_account_type": a["type"],
            "usage": "PRIV",
            "product": a["name"],
            "name": "Mikkel Sørensen",
            "details": a["name"],
            "resource_id": str(uuid.UUID(int=rng.getrandbits(128), version=4)),
            "account_id": {"other": {"scheme_name": "BBAN", "issuer": None, "identification": a["reg"] + a["no"]},
                           "iban": account_iban},
        },
        "balances": balances(balance[key]),
        "transactions": [render(key, e, i) for i, e in enumerate(booked[key])],
    })

OUT.write_text(json.dumps({"accounts": accounts}, ensure_ascii=False, indent=1), encoding="utf-8")

# ---------------------------------------------------------------- summary
print(f"Wrote {OUT} ({START + timedelta(days=1)} .. {END})")
print(f"Closing balances: main {balance[MAIN]:.2f}, savings {balance[SAVINGS]:.2f}")
window = END - timedelta(days=90)
for label, since in [("Last 90 days", window), ("All 182 days", START)]:
    rows = [e for e in booked[MAIN] if e["date"] > since]
    salary = sum(e["amount"] for e in rows if e["text"].startswith("LØN"))
    stakes = sum(e["amount"] for e in rows if e["mcc"] == "7995")
    wins = sum(e["amount"] for e in rows if e["kind"] == "CRDT" and any(e["text"] == o[2] for o in OPERATORS.values()))
    print(f"{label}: salary {salary:,.0f}  stakes {stakes:,.0f} ({sum(1 for e in rows if e['mcc'] == '7995')} deposits)"
          f"  winnings {wins:,.0f}  net loss {stakes - wins:,.0f} ({(stakes - wins) / salary:.0%} of salary)")
by_month = defaultdict(lambda: [0.0, 0.0])
for e in booked[MAIN]:
    k = f"{e['date']:%Y-%m}"
    if e["mcc"] == "7995":
        by_month[k][0] += e["amount"]
    if e["kind"] == "CRDT" and any(e["text"] == o[2] for o in OPERATORS.values()):
        by_month[k][1] += e["amount"]
for k in sorted(by_month):
    print(f"  {k}: stakes {by_month[k][0]:>8,.0f}  winnings {by_month[k][1]:>8,.0f}")
