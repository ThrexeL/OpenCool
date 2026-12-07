"""Decode Outbyte .lng resource files and surface UI/feature text."""
from pathlib import Path
import sys

sys.stdout.reconfigure(encoding="utf-8", errors="replace")

TARGET = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("Lang")
OUT = Path(__file__).resolve().parent / "data"

for path in sorted(TARGET.glob("*.lng")):
    raw = path.read_bytes()
    # Try UTF-16LE after skipping a possible binary header; fall back to raw.
    text = raw.decode("utf-16-le", errors="replace")
    (OUT / f"{path.stem}.lang.txt").write_text(text, encoding="utf-8")
    if path.name == "enu.lng":
        print("first 64 bytes:", raw[:64].hex(" "))
        lines = [ln.strip() for ln in text.splitlines() if ln.strip()]
        print(f"{path.name}: raw={len(raw)}B, utf16 lines={len(lines)}")
        for ln in lines[:120]:
            print(repr(ln[:180]))
