#!/usr/bin/env python3
"""Extract Section 2's code and title columns from the pinned Visa PDF."""

import argparse
import hashlib
import json
import re
from pathlib import Path

import pdfplumber


SOURCE = {
    "edition": "October 2026",
    "url": "https://www.visa.com/vcom-assets/content/dam/VCOM/download/merchants/visa-merchant-data-standards-manual.pdf",
    "sha256": "c4a4d1f554dff987ecc2c4841a5f86bec9fa17612ba7c7633c350b24017ce334",
}


def extract_entries(pdf):
    entries = {}
    with pdfplumber.open(pdf) as manual:
        # Section 2's tables occupy physical PDF pages 27 through 107.
        for page in manual.pages[26:107]:
            words = page.extract_words()
            codes = [
                word for word in words
                if 50 <= word["x0"] < 70 and re.fullmatch(r"[0-9]{4}", word["text"])
            ]
            shaded_cells = [
                rect for rect in page.rects
                if rect["fill"] and rect["non_stroking_color"] == 0.851
            ]
            name_cells = [
                rect for rect in shaded_cells if 48 < rect["x0"] < 52 and 78 < rect["x1"] < 83
            ]
            title_cells = [
                rect for rect in shaded_cells if 80 < rect["x0"] < 84 and 285 < rect["x1"] < 290
            ]
            for index, code_word in enumerate(codes):
                code = code_word["text"]
                top = code_word["top"]
                next_top = codes[index + 1]["top"] - 3 if index + 1 < len(codes) else page.height
                if 3000 <= int(code) < 4000:
                    # The travel tables shade the code cell for the entire merchant-name row.
                    cells = [rect for rect in name_cells if rect["top"] <= top + 3 < rect["bottom"]]
                    if len(cells) != 1:
                        raise ValueError(f"Could not locate merchant-name row for MCC {code}")
                else:
                    # General MCC tables shade each title line, including wrapped lines.
                    cells = [rect for rect in title_cells if top - 4 <= rect["top"] < next_top]
                    if not any(rect["top"] <= top + 3 < rect["bottom"] for rect in cells):
                        raise ValueError(f"Could not locate title for MCC {code}")
                title = " ".join(
                    word["text"] for word in words if 82 <= word["x0"] < 288
                    and any(rect["top"] <= word["top"] + 3 < rect["bottom"] for rect in cells)
                )
                if not title or code in entries:
                    raise ValueError(f"Empty title or duplicate MCC {code} on page {page.page_number}")
                entries[code] = {"code": code, "title": title, "pdfPage": page.page_number}
    if len(entries) != 938:
        raise ValueError(f"Expected 938 MCCs in this edition, found {len(entries)}")
    return [entries[code] for code in sorted(entries)]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pdf", type=Path)
    args = parser.parse_args()
    if hashlib.sha256(args.pdf.read_bytes()).hexdigest() != SOURCE["sha256"]:
        parser.error("Expected the pinned October 2026 edition of the Visa manual")

    entries = extract_entries(args.pdf)
    source = json.dumps(SOURCE, indent=2).replace("\n", "\n  ")
    rows = ",\n".join(f"    {json.dumps(entry, ensure_ascii=False)}" for entry in entries)
    print(f'{{\n  "source": {source},\n  "entries": [\n{rows}\n  ]\n}}')


if __name__ == "__main__":
    main()
