"""Static triage of the installed Camomile application (read-only against target)."""
from __future__ import annotations

import hashlib
import os
import re
import struct
import sys
from pathlib import Path

TARGET = Path(sys.argv[1]) if len(sys.argv) > 1 else Path("Camomile")
OUT = Path(__file__).resolve().parent

ASCII_RE = re.compile(rb"[\x20-\x7e]{5,}")
UTF16_RE = re.compile(rb"(?:[\x20-\x7e]\x00){4,}")

KEYWORDS = re.compile(
    r"intel|amd|ryzen|msr|cpu|core|temperature|thermal|undervolt|overclock|"
    r"throttle|frequency|voltage|power|watt|fan|speed|driver|service|kernel|"
    r"camomile|outbyte|http|www\.|\.com|\.net|registry|software\\|system32|"
    r"admin|privileg|license|trial|serial|activat|telemetry|analytic|google|"
    r"hwhelper|obdrv|debugg|log|crash|error|exception|update|version",
    re.IGNORECASE,
)


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def pe_info(path: Path) -> dict:
    data = path.read_bytes()[:0x4000]
    if data[:2] != b"MZ":
        return {}
    e_lfanew = struct.unpack_from("<I", data, 0x3C)[0]
    if e_lfanew + 24 > len(data) or data[e_lfanew:e_lfanew + 4] != b"PE\0\0":
        return {}
    coff = e_lfanew + 4
    machine, sections, timestamp = struct.unpack_from("<HHI", data, coff)
    size_opt = struct.unpack_from("<H", data, coff + 16)[0]
    opt = coff + 20
    magic = struct.unpack_from("<H", data, opt)[0]
    return {
        "machine": hex(machine),
        "sections": sections,
        "timestamp": timestamp,
        "pe_magic": hex(magic),
    }


def extract_strings(path: Path) -> tuple[list[str], list[str]]:
    data = path.read_bytes()
    ascii_strings = sorted({m.decode("ascii", "replace") for m in ASCII_RE.findall(data)})
    utf16_strings = sorted(
        {m.decode("utf-16-le", "replace") for m in UTF16_RE.findall(data)}
    )
    return ascii_strings, utf16_strings


def sniff_text(path: Path) -> str:
    data = path.read_bytes()[:4096]
    for enc in ("utf-8-sig", "utf-16-le", "utf-16-be", "latin-1"):
        try:
            text = data.decode(enc)
            if text.count("\x00") < len(text) // 10:
                return f"{enc}: {text[:300]!r}"
        except UnicodeDecodeError:
            continue
    return "binary/unknown"


def main() -> None:
    (OUT / "data").mkdir(parents=True, exist_ok=True)
    inventory: list[str] = []
    interesting: list[str] = []

    for path in sorted(TARGET.rglob("*")):
        if not path.is_file():
            continue
        rel = path.relative_to(TARGET).as_posix()
        info = pe_info(path)
        inventory.append(
            f"{rel}\t{path.stat().st_size}\t{sha256(path)}\t"
            f"{info.get('machine', '')}\t{info.get('sections', '')}\t"
            f"{info.get('timestamp', '')}"
        )
        if path.suffix.lower() not in {".exe", ".dll", ".bpl"}:
            continue
        ascii_strings, utf16_strings = extract_strings(path)
        with (OUT / "data" / f"{rel.replace('/', '__')}.ascii.txt").open(
            "w", encoding="utf-8"
        ) as f:
            f.write("\n".join(ascii_strings))
        with (OUT / "data" / f"{rel.replace('/', '__')}.utf16.txt").open(
            "w", encoding="utf-8"
        ) as f:
            f.write("\n".join(utf16_strings))
        hits = [s for s in ascii_strings + utf16_strings if KEYWORDS.search(s)]
        if hits:
            interesting.append(f"\n===== {rel} ({len(hits)} keyword hits) =====")
            interesting.extend(hits)

    (OUT / "inventory.tsv").write_text("\n".join(inventory), encoding="utf-8")
    (OUT / "interesting-strings.txt").write_text("\n".join(interesting), encoding="utf-8")

    misc = []
    for rel in ("Data/main.ini", "EULA.rtf", "unins000.dat", "unins000.src"):
        p = TARGET / rel
        if p.exists():
            misc.append(f"===== {rel} =====\n{sniff_text(p)}")
    (OUT / "misc-sniff.txt").write_text("\n".join(misc), encoding="utf-8")
    print(f"files: {len(inventory)}")
    print("wrote inventory.tsv, interesting-strings.txt, misc-sniff.txt, data/*.txt")


if __name__ == "__main__":
    main()
