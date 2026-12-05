#!/usr/bin/env python3
"""Gibt die Änderungen einer Version aus src/Corenook/changelog.txt aus (für Release-Notizen)."""
import sys, re, pathlib
ver = sys.argv[1]
text = pathlib.Path(__file__).resolve().parent.parent.joinpath("src/Corenook/changelog.txt").read_text(encoding="utf-8")
out, on = [], False
for line in text.splitlines():
    if line.startswith("## "):
        on = re.match(r"## " + re.escape(ver) + r"\b", line) is not None
        continue
    if on and line.strip():
        out.append(line)
print("\n".join(out) if out else "Siehe Änderungsprotokoll in Corenook.")
