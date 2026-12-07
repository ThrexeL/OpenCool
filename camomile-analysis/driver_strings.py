"""Extract notable strings from the Outbyte kernel driver."""
import re
import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8", errors="replace")
p = Path(r"C:\ProgramData\Outbyte\Camomile\1.x\Drivers\DrvHWX64.sys")
data = p.read_bytes()
ascii_s = set(m.decode("ascii", "replace") for m in re.findall(rb"[\x20-\x7e]{4,}", data))
utf16_s = set(
    m.decode("utf-16-le", "replace")
    for m in re.findall(rb"(?:[\x20-\x7e]\x00){3,}", data)
)
pat = re.compile(
    r"obdrv|drvhw|camomile|outbyte|\\\\\.\\|device|msr|ioctl|power|rdmsr|wrmsr|"
    r"intel|amd|acpi|thermal|0x[0-9a-f]{4,}|\\Registry|\\DosDevices|Service",
    re.IGNORECASE,
)
for label, strings in (("ASCII", ascii_s), ("UTF16", utf16_s)):
    hits = sorted(s for s in strings if pat.search(s))
    print(f"== {label}: {len(hits)} hits ==")
    for s in hits:
        print(s[:220])
