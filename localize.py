"""Rebuild the Simplified Chinese UI for the exact upstream v2.2.2 Windows x64 release."""
from pathlib import Path
import argparse
import hashlib
import json
from struct import pack_into, unpack_from, iter_unpack

ORIGINAL = "e3f02d1793df9cd58fcc71af25c518ed3d35ed6c06a624e636325f4ed9cea1d8"
LOCALIZED = "1580232c52959db3ede874cdcb50e66f1ae3f0ce5347b9bb41f28b310e4c66f8"


def string_hash(raw):
    h = 0
    for (unit,) in iter_unpack("<H", raw):
        h = (h + unit) * 1025 & 0xffffffff
        h ^= h >> 6
    h = h * 9 & 0xffffffff
    h ^= h >> 11
    return (h * 32769 & 0x3fffffff) or 1


def rebuild(source, destination):
    data = bytearray(source.read_bytes())
    if hashlib.sha256(data).hexdigest() != ORIGINAL:
        raise ValueError("Expected pristine Karaoke Battle v2.2.2 Windows x64 data/app.so")
    rows = json.loads(Path(__file__).with_name("zh-CN.json").read_text(encoding="utf-8-sig"))
    for offset, text in rows:
        h, n = unpack_from("<IQ", data, offset + 4)
        padded = (n + 15) // 16 * 16
        start = offset + 16
        new = text.encode("utf-16-le")
        if string_hash(data[start:start+n]) != h or (len(new)+15)//16*16 != padded:
            raise ValueError(f"Unexpected resource at {offset}")
        pack_into("<IQ", data, offset + 4, string_hash(new), len(new))
        data[start:start+padded] = new.ljust(padded, b"\0")
    if hashlib.sha256(data).hexdigest() != LOCALIZED:
        raise ValueError("Localization verification failed")
    with destination.open("xb") as out:
        out.write(data)
    print("Verified", len(rows), "UI entries.", LOCALIZED)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("original", type=Path)
    parser.add_argument("new_file", type=Path)
    args = parser.parse_args()
    rebuild(args.original, args.new_file)
