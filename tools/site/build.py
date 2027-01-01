#!/usr/bin/env python3
"""Builds the website for GitHub Pages: docs/ plus llms.txt, with the contact details filled in.

The postal address is not stored in this public repository. It comes from the environment
(in GitHub Actions from secrets): SITE_NAME, SITE_STREET, SITE_CITY, SITE_EMAIL.

  python tools/site/build.py OUTPUT_FOLDER
"""

import html
import os
import shutil
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FIELDS = ("NAME", "STREET", "CITY", "EMAIL")


def main():
    if len(sys.argv) != 2:
        sys.exit(__doc__)
    values = {field: os.environ.get(f"SITE_{field}", "").strip() for field in FIELDS}
    missing = [f"SITE_{field}" for field, value in values.items() if not value]
    if missing:
        sys.exit("Not set: " + ", ".join(missing))

    target = Path(sys.argv[1]).resolve()
    if target.exists():
        sys.exit(f"{target} already exists")
    shutil.copytree(ROOT / "docs", target, ignore=shutil.ignore_patterns("_vorschau"))
    shutil.copy(ROOT / "llms.txt", target / "llms.txt")

    for page in target.glob("*.html"):
        text = page.read_text(encoding="utf-8")
        for field, value in values.items():
            text = text.replace(f"@@{field}@@", html.escape(value))
        if "@@" in text:
            sys.exit(f"{page.name}: a placeholder is left")
        page.write_text(text, encoding="utf-8")


if __name__ == "__main__":
    main()
