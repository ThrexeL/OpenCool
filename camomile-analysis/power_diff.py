"""Compare the Camomile power scheme against Windows Balanced."""
from pathlib import Path
import re

BASE = Path(__file__).resolve().parent


def parse(name: str) -> dict:
    text = (BASE / name).read_text(encoding="utf-8", errors="replace")
    out = {}
    sg = setting = None
    for line in text.splitlines():
        m = re.search(r"Subgroup GUID: (\S+)\s+\(([^)]*)\)", line)
        if m:
            sg = m.group(2) or m.group(1)
            continue
        m = re.search(r"Power Setting GUID: (\S+)\s+\(([^)]*)\)", line)
        if m:
            setting = m.group(2) or m.group(1)
            continue
        m = re.search(r"Current (AC|DC) Power Setting Index: (\S+)", line)
        if m and sg and setting:
            out[(sg, setting, m.group(1))] = m.group(2)
    return out


a = parse("power-camomile.txt")
b = parse("power-balanced.txt")
keys = sorted(set(a) | set(b))
print(f"settings compared: {len(keys)}")
for k in keys:
    if a.get(k) != b.get(k):
        print(f"{k[0]} / {k[1]} / {k[2]}: camomile={a.get(k)} balanced={b.get(k)}")
