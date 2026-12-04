#!/usr/bin/env python3
"""Generate a minimal Kenshi FCS format-16 .mod header file for TimeLightBounce."""
import os
import struct
import sys


def write_string(buf: bytearray, s: str):
    b = s.encode("utf-8")
    buf += struct.pack("<i", len(b))
    buf += b


def make_mod(out_path: str, author: str, desc: str):
    buf = bytearray()
    buf += struct.pack("<i", 16)
    buf += struct.pack("<i", 1)
    write_string(buf, author)
    write_string(buf, desc)
    write_string(buf, "")
    write_string(buf, "")
    buf += struct.pack("<ii", 0, 0)
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    with open(out_path, "wb") as f:
        f.write(buf)
    print(f"Wrote {out_path} ({len(buf)} bytes)")


if __name__ == "__main__":
    dst = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "TimeLightBounce.mod")
    make_mod(
        dst,
        "TimeLight contributors",
        "TimeLight Bounce 1.0.0: real-time 120 Hz soft-body breast physics for all female models, glute physics for all organic female and male models (including synced soft clothing), and subtle male chest pec physics for MeitouClient.",
    )
