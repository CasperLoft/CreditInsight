"""Generate a synthetic two-account UC1-01 budget fixture for Mock ASPSP.

Run: python3 tools/mock-aspsp/generate_uc1_fixture.py [YYYY-MM-DD] [OUTPUT_PATH]
The requested end date anchors a fixed, repeatable 45-day transaction history.
"""

from datetime import timedelta
from mockbank import Bank, args, next_banking_day

end, output, variant = args(__file__, "mock-aspsp-uc1-realistic.json")
if variant != "original":
    raise SystemExit("UC1 fixture supports only the original MCC variant")

bank = Bank("UC1 Syntetisk Test v2", end, seed=202)
bank.account("main", "UC", "9570", "0081947310", "UC1 Lønkonto", "CACC", opening=10000.00)
bank.account("savings", "US", "9570", "0081947329", "UC1 Opsparing", "SVGS", opening=5000.00)
bank.add(next_banking_day(end - timedelta(days=45)), "main", "CRDT", 25000.00,
         "LØN EKSEMPEL ARBEJDSPLADS", "Eksempel Arbejdsplads", code="transfer")
bank.add(next_banking_day(end - timedelta(days=40)), "main", "DBIT", 7500.00,
         "BS HUSLEJE EKSEMPEL BOLIG", "Eksempel Bolig", code="direct_debit", essential=True)
bank.add(next_banking_day(end - timedelta(days=39)), "main", "DBIT", 500.00,
         "BS EKSEMPEL ENERGI EL", "Eksempel Energi", code="direct_debit", essential=True)
bank.add(end - timedelta(days=30), "main", "DBIT", 2000.00,
         "NETTO EKSEMPEL BY", "Netto", mcc="5411")
bank.add(end - timedelta(days=15), "main", "DBIT", 600.00,
         "CAFE EKSEMPEL BY", "Café Eksempel", mcc="5812")
bank.transfer(end - timedelta(days=10), "main", "savings", 1000.00)
bank.simulate()
bank.write(output)
print("Expected across both accounts: 7 transactions; DKK in 26000.00, out 11600.00, net 14400.00.")
print("Expected budget: income 25000.00, fixed 8000.00, variable 2600.00, disposable 17000.00, remaining 14400.00.")
print("Own-account transfer: 1000.00 on each account; excluded from categorized budget.")
print("Categorization status and any incomplete-categorization flag depend on configuration.")
