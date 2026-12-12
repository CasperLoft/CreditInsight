"""Sofie Nielsen (fictional), 29, nurse in Odense: the stable baseline that should raise no flags.

Steady salary with a varying shift supplement, rent at about 30% of income, 5,000 DKK saved every payday, ordinary
spending, one summer holiday abroad and a few MobilePay credits from friends splitting bills.

    python generate_dk_baseline.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
"""

from datetime import date, timedelta

from mockbank import Bank, args, next_banking_day

END, OUT, MCC_VARIANT = args(__file__, "mock-aspsp-dk-baseline.json")
bank = Bank("Sofie Nielsen", END, seed=101)
bank.account("main", "SL", "9570", "0031884520", "Lønkonto", "CACC", opening=14500.00)
bank.account("savings", "SO", "9570", "0031884538", "Opsparingskonto", "SVGS", opening=61000.00)
rng = bank.rng

for pay in bank.paydays():
    supplement = rng.choice([0.00, 640.50, 1180.25, 1525.00])
    bank.add(pay, "main", "CRDT", 24650.00 + supplement, "LØN FYNS FÆLLESSYGEHUS", "Fyns Fællessygehus",
             code="transfer", order=0, tag="income")
    bank.transfer(pay, "main", "savings", 5000.00)

for y, m in bank.months():
    first = next_banking_day(date(y, m, 1))
    for text, party, amount in [
        ("BS HUSLEJE FYNSBO BOLIGFORENING", "Fynsbo Boligforening", 7350.00),
        ("BS ENERGI FYN", "Energi Fyn", rng.choice([362.00, 398.50, 441.00, 468.25])),
        ("BS YOUSEE INTERNET", "YouSee", 279.00),
        ("BS CALL ME", "CallMe", 99.00),
        ("BS ALM. BRAND FORSIKRING", "Alm. Brand", 368.00),
        ("BS DSR A-KASSE OG FAGFORENING", "Dansk Sygeplejeråd", 610.00),
    ]:
        bank.add(first, "main", "DBIT", amount, text, party, code="direct_debit", order=1, essential=True)
    for day, text, amount, mcc in [(4, "SATS ODENSE", 299.00, "7997"), (9, "NETFLIX.COM", 129.00, "4899"),
                                   (15, "SPOTIFY", 109.00, "5815")]:
        bank.add(date(y, m, day), "main", "DBIT", amount, text, mcc=mcc, order=2, essential=True)

GROCERS = ["NETTO ODENSE C", "REMA 1000 VESTERGADE", "FØTEX ODENSE", "LIDL DALUM", "COOP 365 ODENSE SV"]
EATING = [("JUST EAT", "5814"), ("CAFE KORT & GODT ODENSE", "5812"), ("STARBUCKS ODENSE BANEGÅRD", "5814"),
          ("RESTAURANT MUNKEBO", "5812")]
SHOPS = ["MATAS ODENSE", "H&M ROSENGÅRDCENTRET", "NORMAL ODENSE", "BOG & IDE ODENSE", "APOTEKET ODENSE"]
FRIENDS = ["Camilla Berg", "Louise Dahl", "Rasmus Kjær"]

for d in bank.days():
    if rng.random() < 0.55:
        bank.add(d, "main", "DBIT", rng.uniform(70, 420), rng.choice(GROCERS), mcc="5411")
    if rng.random() < 0.10:
        name, mcc = rng.choice(EATING)
        bank.add(d, "main", "DBIT", rng.uniform(45, 380), name, mcc=mcc)
    if rng.random() < 0.06:
        bank.add(d, "main", "DBIT", rng.uniform(150, 700), rng.choice(SHOPS), mcc="5311")
    if rng.random() < 0.05:
        bank.add(d, "main", "DBIT", rng.uniform(22, 48), "FYNBUS ODENSE", mcc="4111")
    if rng.random() < 0.05:
        friend = rng.choice(FRIENDS)
        bank.add(d, "main", "DBIT", rng.choice([50, 100, 150, 200]), f"MobilePay {friend}", friend, code="transfer")
    if rng.random() < 0.03:
        friend = rng.choice(FRIENDS)
        bank.add(d, "main", "CRDT", rng.choice([100, 150, 250, 300]), f"MobilePay {friend}", friend,
                 code="transfer", tag="p2p")

# One holiday about four months before the end date, flights booked seven weeks ahead.
holiday = bank.end - timedelta(days=125)
bank.add(holiday - timedelta(days=50), "main", "DBIT", 2348.00, "NORWEGIAN AIR SHUTTLE", mcc="4511")
bank.add(holiday - timedelta(days=50), "main", "DBIT", 3120.00, "BOOKING.COM HOTEL MALAGA", mcc="7011")
for offset in range(7):
    for _ in range(rng.randint(2, 4)):
        bank.add(holiday + timedelta(days=offset), "main", "DBIT", rng.uniform(60, 520),
                 rng.choice(["MERCADONA MALAGA", "RESTAURANTE EL PIMPI", "CAFE CENTRAL MALAGA", "ZARA MALAGA"]),
                 mcc="5812")

bank.simulate()
bank.write(OUT, MCC_VARIANT)
bank.summary("main")
