"""Henrik Madsen (fictional), 31, sales consultant in Copenhagen: overspending without gambling.

Good salary with a varying commission, but rent at about a third of income, many subscriptions, takeaway most
days, nights out every weekend and online shopping on instalments. No savings account. Each month he spends more than
he earns, so the overdraft (15,000 DKK limit) is used before payday and the balance drifts lower; overdraft interest
appears at quarter end. Should raise SPENDING_EXCEEDS_INCOME and unusual spending, never the gambling flag.

He also pays for adult content, a talking point on the ethics of data sharing: OnlyFans creator subscriptions (one,
then two, then three), OnlyFans tips and pay-per-view on some evenings, live cam tokens billed under a discreet
descriptor (fictional), and a Sinful.dk order after most paydays. All but Sinful carry MCC 5967 (Adult Content and
Services); Sinful carries 5999, as a webshop for physical goods would. Foreign charges are in USD plus 25% VAT. The
MCC reveals sex-life data (a GDPR Art. 9 special category) even where the descriptor is discreet, and without MCCs the
merchant names still give most of it away.

    python generate_dk_overspending.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
"""

import random
from datetime import date, timedelta

from mockbank import Bank, args, last_banking_day, next_banking_day

TRIM = 0.23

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

# The adult content below replaces part of his eating out and online shopping, so his totals stay about the same.
# A generator of its own drops those payments, so his other transactions are drawn as before.
trim_rng = random.Random(404)
bank.events = [e for e in bank.events
               if e["mcc"] not in ("5812", "5813", "5814", "5691") or trim_rng.random() >= TRIM]

# Adult content, from its own generator so it can change without moving his other transactions.
adult_rng = random.Random(909)


def usd(amount):
    """A USD price with 25% Danish VAT, as charged to a Danish card in DKK."""
    return amount * 1.25 * adult_rng.uniform(6.42, 6.71)


def adult(d, amount, text, counterparty, mcc="5967"):
    bank.add(d, "main", "DBIT", amount, text, counterparty, mcc=mcc, order=3, tag="adult")


# Creator subscriptions renew monthly on the day they started; (first month, day, USD price before VAT).
for i, (y, m) in enumerate(months):
    for first_month, day, price in [(0, 3, 9.99), (2, 14, 14.99), (4, 25, 7.50)]:
        if i >= first_month:
            adult(date(y, m, day), usd(price), "ONLYFANS.COM LONDON", "OnlyFans")
for d in bank.days():
    months_in = (d - bank.start).days / 30.4
    # Tips and pay-per-view messages, more around the weekend and in the last three months.
    if adult_rng.random() < (0.16 if months_in >= 3 else 0.07) * (1.6 if d.weekday() >= 4 else 1.0):
        adult(d, usd(adult_rng.choice([5.00, 5.00, 10.00, 10.00, 15.00, 20.00, 25.00, 50.00])),
              "ONLYFANS.COM LONDON", "OnlyFans")
    # Live cam tokens in fixed packs, from the second month.
    if months_in >= 1 and adult_rng.random() < (0.09 if months_in >= 3 else 0.04):
        adult(d, adult_rng.choice([89.00, 179.00, 179.00, 359.00, 899.00]), "DGB*VELVETPAY LIMASSOL CY",
              "Velvetpay Digital Ltd")
# A webshop order a few days after most paydays; always after the latest one.
paydays = bank.paydays()
for pay in paydays:
    if pay == paydays[-1] or adult_rng.random() < 0.6:
        adult(pay + timedelta(days=adult_rng.randint(1, 4)),
              adult_rng.choice([249.00, 399.00, 549.00, 699.00, 1099.00, 1499.00]) - adult_rng.choice([0, 0, 50.00]),
              "SINFUL.DK", "Sinful ApS", mcc="5999")

bank.simulate()
bank.write(OUT, MCC_VARIANT)
bank.summary("main")
rows = [e for e in bank.booked["main"] if e["tag"] == "adult" and bank.days_before_end(e["date"]) < 90]
print(f"Adult content in the last 90 days: {len(rows)} transactions, {sum(e['amount'] for e in rows):,.0f} DKK")
