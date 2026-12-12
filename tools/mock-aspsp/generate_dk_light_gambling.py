"""Mette Andersen (fictional), 41, pedagogue in Vejle, single mother: recreational gambling below the flag.

A Danske Spil lotto subscription, a small Bet365 bet on about half of the weekends and an occasional scratch card,
about 500 DKK a month in total with no growth, no chasing and no drawing on savings. She is the counterpart to
Mikkel Sørensen: the gambling flag should stay silent. Income includes the quarterly child benefit.

    python generate_dk_light_gambling.py [END_DATE yyyy-mm-dd] [OUTPUT_PATH]
"""

from datetime import date

from mockbank import Bank, args, next_banking_day

END, OUT, MCC_VARIANT = args(__file__, "mock-aspsp-dk-light-gambling.json")
bank = Bank("Mette Andersen", END, seed=202)
bank.account("main", "ML", "9570", "0047201163", "Lønkonto", "CACC", opening=7800.00)
bank.account("savings", "MO", "9570", "0047201171", "Opsparingskonto", "SVGS", opening=24500.00)
rng = bank.rng

for pay in bank.paydays():
    bank.add(pay, "main", "CRDT", 23940.00, "LØN BØRNEHUSET SOLSIKKEN", "Børnehuset Solsikken",
             code="transfer", order=0, tag="income")
    bank.transfer(pay, "main", "savings", 2000.00)

for y, m in bank.months():
    if m in (1, 4, 7, 10):
        bank.add(next_banking_day(date(y, m, 20)), "main", "CRDT", 3672.00,
                 "BØRNE- OG UNGEYDELSE UDBETALING DANMARK", "Udbetaling Danmark", code="transfer", order=0,
                 tag="income")
    first = next_banking_day(date(y, m, 1))
    for text, party, amount in [
        ("BS HUSLEJE AB SKOVGÅRDEN", "AB Skovgården", 8450.00),
        ("BS NORLYS EL", "Norlys", rng.choice([468.00, 512.50, 547.00])),
        ("BS TELIA", "Telia", 149.00),
        ("BS TOPDANMARK FORSIKRING", "Topdanmark", 455.00),
        ("BS TOPDANMARK BILFORSIKRING", "Topdanmark", 390.00),
        ("BS BUPL A-KASSE OG FAGFORENING", "BUPL", 598.00),
        ("BS SFO-BETALING VEJLE KOMMUNE", "Vejle Kommune", 1850.00),
        ("BS DANSKE SPIL LOTTO ABONNEMENT", "Danske Spil A/S", 156.00),
    ]:
        tag = "gambling" if "DANSKE SPIL" in text else None
        bank.add(first, "main", "DBIT", amount, text, party, code="direct_debit", order=1, essential=True,
                 tag=tag)
    for day, text, amount, mcc in [(5, "VEJLE SVØMMEKLUB", 240.00, "7997"), (8, "NETFLIX.COM", 129.00, "4899"),
                                   (11, "VIAPLAY", 149.00, "4899"), (14, "SPOTIFY FAMILY", 179.00, "5815")]:
        bank.add(date(y, m, day), "main", "DBIT", amount, text, mcc=mcc, order=2, essential=True)

GROCERS = ["NETTO VEJLE C", "REMA 1000 VEJLE Ø", "FØTEX VEJLE", "BILKA VEJLE", "LIDL VEJLE"]
SHOPS = ["MATAS VEJLE", "H&M BRYGGEN VEJLE", "SPORT 24 VEJLE", "NORMAL VEJLE", "BR LEGETØJ VEJLE"]

for d in bank.days():
    if rng.random() < 0.65:
        bank.add(d, "main", "DBIT", rng.uniform(90, 520), rng.choice(GROCERS), mcc="5411")
    if rng.random() < 0.08:
        bank.add(d, "main", "DBIT", rng.uniform(280, 620), "Q8 VEJLE", mcc="5541")
    if rng.random() < 0.07:
        bank.add(d, "main", "DBIT", rng.uniform(120, 420), rng.choice(["JUST EAT", "MCDONALDS VEJLE", "SUNSET BOULEVARD VEJLE"]), mcc="5814")
    if rng.random() < 0.06:
        bank.add(d, "main", "DBIT", rng.uniform(100, 650), rng.choice(SHOPS), mcc="5311")
    if rng.random() < 0.04:
        friend = rng.choice(["Pia Mortensen", "Lene Juhl"])
        bank.add(d, "main", "DBIT", rng.choice([50, 100, 200]), f"MobilePay {friend}", friend, code="transfer")
    # Football bet on about half of the weekends: one deposit, no re-deposit, the same small sizes all year.
    if d.weekday() == 5 and rng.random() < 0.55:
        stake = rng.choice([50, 100, 100, 150, 200])
        bank.add(d, "main", "DBIT", stake, "BET365 GIBRALTAR", "Hillside (Sports) GP Ltd", mcc="7995",
                 tag="gambling")
        if rng.random() < 0.25:
            bank.add(date.fromordinal(d.toordinal() + 1), "main", "CRDT", round(stake * rng.uniform(1.5, 3.0) / 10) * 10,
                     "BET365 UDBETALING", "Hillside (Sports) GP Ltd", code="transfer", tag="winnings")
    if d.day == 16 and rng.random() < 0.7:
        bank.add(d, "main", "DBIT", 50.00, "DANSKE SPIL ONLINE SKRABESPIL", "Danske Spil A/S", mcc="7995",
                 tag="gambling")

bank.simulate()
bank.write(OUT, MCC_VARIANT)
bank.summary("main")
