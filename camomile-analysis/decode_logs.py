"""Decode Camomile's UTF-16LE logs to UTF-8 for searching."""
from pathlib import Path

src = Path(__file__).resolve().parent / "runtime" / "Camomile" / "1.x" / "Logs"
for p in src.glob("*.log"):
    out = p.with_suffix(".utf8.log")
    out.write_text(p.read_bytes().decode("utf-16-le", errors="replace"), encoding="utf-8")
    print(p.name, "->", out.name)
