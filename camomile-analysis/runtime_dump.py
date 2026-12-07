"""Copy Camomile runtime evidence into the workspace and summarize it."""
from __future__ import annotations

import shutil
import sqlite3
import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8", errors="replace")

SRC = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("Outbyte")
DST = Path(__file__).resolve().parent / "runtime"

for rel in (
    "Camomile/1.x/Data/Minidump.db",
    "Camomile/1.x/Data/ProgramAutopilot.db",
    "Common/CoolModeStats.db",
    "Camomile/1.x/Logs/Camomile.log",
    "Camomile/1.x/Logs/CamomileInternal.log",
):
    src = SRC / rel
    if not src.exists():
        continue
    out = DST / rel
    out.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(src, out)
    for suffix in ("-wal", "-shm"):
        side = Path(str(src) + suffix)
        if side.exists():
            shutil.copy2(side, Path(str(out) + suffix))

print("== SQLite schemas and samples ==")
for db in sorted((DST / "Camomile/1.x/Data").glob("*.db")) + sorted(
    (DST / "Common").glob("*.db")
):
    print(f"\n--- {db.relative_to(DST)} ---")
    con = sqlite3.connect(f"file:{db}?mode=ro", uri=True)
    try:
        tables = [
            r[0]
            for r in con.execute(
                "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name"
            )
        ]
        print("tables:", tables)
        for t in tables:
            ddl = con.execute(
                "SELECT sql FROM sqlite_master WHERE type='table' AND name=?", (t,)
            ).fetchone()[0]
            print(f"  [{t}] {ddl}")
            try:
                rows = con.execute(f'SELECT * FROM "{t}" LIMIT 5').fetchall()
                for row in rows:
                    print("    ", tuple(str(v)[:100] for v in row))
            except sqlite3.Error as e:
                print("    read error:", e)
    finally:
        con.close()

print("\n== Log tails ==")
for log in sorted((DST / "Camomile/1.x/Logs").glob("*.log")):
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    print(f"\n--- {log.name}: {len(lines)} lines ---")
    for ln in lines[-60:]:
        print(ln[:240])
