"""Henrik Madsen (fictional), 31, sales consultant in Copenhagen: overspending without gambling.

Good salary with a varying commission, but rent at about a third of income, many subscriptions, takeaway most
days, nights out every weekend and online shopping on instalments. No savings account. Each month he spends more than
he earns, so the overdraft (15,000 DKK limit) is used before payday and the balance drifts lower; overdraft interest
appears at quarter end. Should raise NEGATIVE_DISPOSABLE and unusual spending, never the gambling flag.

    python generate_dk_overspending.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
"""

from datetime import date

from mockbank import Bank, args, last_banking_day, next_banking_day

END, OUT, MCC_VARIANT = args(__file__, "mock-aspsp-dk-overspending.json")
bank = Bank("Henrik Madsen", END, seed=303)
bank.account("main", "HL", "9570", "0058830417", "Lønkonto", "CACC", opening=12000.00, credit_limit=15000.00)
rng = bank.rng

for pay in bank.paydays():
    commission = rng.choice([0.00, 1250.00, 2400.00, 3900.00])
    bank.add(pay, "main", "CRDT", 27900.00 + commission, "LØN NORDVIK MEDIA APS", "Nordvik Media ApS",
             code="transfer", order=0, tag="income")

months = list(bank.months())
for i, (y, m) in enumerate(months):
    first = next_banking_day(date(y, m, 1))
    for text, party, amount in [
        ("BS HUSLEJE EJENDOMSSELSKABET VESTERBRO HAVE", "Ejendomsselskabet Vesterbro Have", 10250.00),
        ("BS NORLYS EL", "Norlys", rng.choice([428.00, 472.75, 515.00])),
        ("BS HIPER INTERNET", "Hiper", 299.00),
        ("BS 3 MOBIL", "3", 249.00),
        ("BS IF FORSIKRING", "If Skadeforsikring", 389.00),
        ("BS ASE A-KASSE", "Ase", 470.00),
    ]:
        bank.add(first, "main", "DBIT", amount, text, party, code="direct_debit", order=1, essential=True)
    for day, text, amount, mcc in [
        (2, "SATS VESTERBRO", 389.00, "7997"), (4, "NETFLIX.COM", 149.00, "4899"), (6, "HBO MAX", 99.00, "4899"),
        (7, "DISNEY PLUS", 129.00, "4899"), (10, "VIAPLAY", 449.00, "4899"), (12, "SPOTIFY", 129.00, "5815"),
        (18, "STORYTEL", 179.00, "5815"), (21, "APPLE.COM/BILL", 59.00, "5818"),
    ]:
        bank.add(date(y, m, day), "main", "DBIT", amount, text, mcc=mcc, order=2, essential=True)
    # A phone bought on four Klarna instalments in the third month, a TV on four more two months later. The card
    # charge carries the retailer's code, 5732 electronics stores.
    if 2 <= i <= 5:
        bank.add(date(y, m, 9), "main", "DBIT", 1249.00, "KLARNA*ELGIGANTEN", "Klarna Bank AB", mcc="5732",
                 order=2, essential=True)
    if i >= 4:
        bank.add(date(y, m, 23), "main", "DBIT", 1124.75, "KLARNA*POWER", "Klarna Bank AB", mcc="5732",
                 order=2, essential=True)
    if m in (3, 6, 9, 12):
        bank.add(last_banking_day(y, m), "main", "DBIT", rng.choice([187.40, 241.15, 298.60]),
                 "RENTER OVERTRÆK", "Banken", code="fee", order=1, essential=True)

GROCERS = ["NETTO ISTEDGADE", "REMA 1000 VESTERBROGADE", "FØTEX VESTERBROGADE", "MENY VÆRNEDAMSVEJ"]
TAKEAWAY = ["WOLT", "WOLT", "JUST EAT", "SUNSET BOULEVARD KBH V"]
EVENING = ["VESTERBRO VINBAR", "KØDBYENS GRILL", "BAR CENTRAL KBH", "NØRREBRO BRYGHUS", "COCKTAILBAR HALMTORVET"]
ONLINE = ["ZALANDO", "AMAZON.DE", "MAGASIN DU NORD", "ASOS", "ELGIGANTEN.DK", "PROSHOP.DK"]

for d in bank.days():
    weekend = d.weekday() >= 4
    if rng.random() < 0.40:
        bank.add(d, "main", "DBIT", rng.uniform(60, 360), rng.choice(GROCERS), mcc="5411")
    if rng.random() < 0.20:
        bank.add(d, "main", "DBIT", rng.uniform(28, 110), "7-ELEVEN KBH V", mcc="5499")
    if rng.random() < 0.40:
        bank.add(d, "main", "DBIT", rng.uniform(140, 390), rng.choice(TAKEAWAY), mcc="5814")
    if rng.random() < 0.10:
        bank.add(d, "main", "DBIT", rng.uniform(280, 950), rng.choice(EVENING), mcc="5812")
    if weekend and d.weekday() in (4, 5) and rng.random() < 0.55:
        for _ in range(rng.randint(1, 3)):
            bank.add(d, "main", "DBIT", rng.uniform(180, 900), rng.choice(EVENING), mcc="5813")
        if rng.random() < 0.5:
            bank.add(d, "main", "DBIT", rng.uniform(160, 420), "DANTAXI", mcc="4121")
    if rng.random() < 0.10:
        bank.add(d, "main", "DBIT", rng.uniform(220, 1600), rng.choice(ONLINE), mcc="5691")
    if rng.random() < 0.08:
        bank.add(d, "main", "DBIT", rng.choice([200, 300]), "REJSEKORT OPTANKNING", mcc="4111")
    if rng.random() < 0.04:
        friend = rng.choice(["Mads Winther", "Nikolaj Brandt", "Julie Friis"])
        bank.add(d, "main", "DBIT", rng.choice([100, 200, 350]), f"MobilePay {friend}", friend, code="transfer")

bank.simulate()
bank.write(OUT, MCC_VARIANT)
bank.summary("main")
