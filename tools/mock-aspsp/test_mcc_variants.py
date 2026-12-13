"""Regression checks for comparable Mock ASPSP persona variants."""

import json
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
GENERATORS = sorted(HERE.glob("generate_dk_*.py"))
VARIANTS = ("mapped", "no-mcc", "unmapped", "unknown")


class MccVariantsTest(unittest.TestCase):
    def test_default_variant_filename_and_invalid_choice(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory)
            for name in ("mockbank.py", "generate_dk_baseline.py"):
                shutil.copy(HERE / name, path / name)
            script = path / "generate_dk_baseline.py"
            subprocess.run([sys.executable, str(script), "2026-12-03", "--mcc-variant", "no-mcc"],
                           check=True, capture_output=True, text=True)
            self.assertTrue((path / "mock-aspsp-dk-baseline-no-mcc.json").exists())
            result = subprocess.run([sys.executable, str(script), "--mcc-variant", "invalid"],
                                    capture_output=True, text=True)
            self.assertNotEqual(0, result.returncode)

    def test_variants_preserve_personas_and_apply_mccs(self):
        catalog = json.loads((ROOT / "CreditInsight.Counterparties/src/main/resources/visa-mcc-catalog.json").read_text())
        labels = json.loads((ROOT / "CreditInsight.Counterparties/src/main/resources/mcc-merchant-labels.json").read_text())
        self.assertIn("6012", {entry["code"] for entry in catalog["entries"]})
        self.assertNotIn("6012", labels)
        self.assertNotIn("0000", {entry["code"] for entry in catalog["entries"]})

        with tempfile.TemporaryDirectory() as directory:
            for generator in GENERATORS:
                output = Path(directory) / "persona.json"
                subprocess.run([sys.executable, str(generator), "2026-12-03", str(output)],
                               check=True, capture_output=True, text=True)
                original = json.loads(output.read_text())
                self.assertTrue(original["accounts"])
                self.assertTrue(all("[" not in a["info"]["name"] for a in original["accounts"]))
                original_transactions = [t for a in original["accounts"] for t in a["transactions"]]
                self.assertTrue(any(t.get("merchant_category_code") for t in original_transactions))
                for variant in VARIANTS:
                    with self.subTest(generator=generator.name, variant=variant):
                        subprocess.run([sys.executable, str(generator), "2026-12-03", str(output),
                                        "--mcc-variant", variant], check=True, capture_output=True, text=True)
                        actual = json.loads(output.read_text())
                        for actual_account, original_account in zip(actual["accounts"], original["accounts"], strict=True):
                            for field in ("name", "product", "details"):
                                self.assertEqual(f"{original_account['info'][field]} [{variant}]",
                                                 actual_account["info"][field])
                                actual_account["info"][field] = original_account["info"][field]
                            for transaction, reference in zip(actual_account["transactions"], original_account["transactions"], strict=True):
                                code = reference.get("merchant_category_code")
                                if code is not None:
                                    if variant == "no-mcc":
                                        self.assertNotIn("merchant_category_code", transaction)
                                    else:
                                        expected = {"mapped": code, "unmapped": "6012", "unknown": "0000"}[variant]
                                        self.assertEqual(expected, transaction.get("merchant_category_code"))
                                else:
                                    self.assertEqual(transaction.get("merchant_category_code"), code)
                                transaction["merchant_category_code"] = code
                        self.assertEqual(original, actual)


if __name__ == "__main__":
    unittest.main()
