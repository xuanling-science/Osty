"""Pack localization and prepared resources for the Godot 4.5 mod loader."""

import argparse
import hashlib
import json
import struct
from pathlib import Path


HEADER = struct.Struct("<4s5I2Q64x8x")
ENTRY = struct.Struct("<QQ16sI")


def align(buffer, boundary):
    buffer.extend(b"\0" * (-len(buffer) % boundary))


def pack_resources(source, output, prepared=None):
    data = bytearray(HEADER.size)
    entries = []
    tables = sorted((source / "localization").glob("*/*.json"))
    if not tables:
        raise ValueError(f"No localization tables found under {source}")

    assets = {path.relative_to(source): path for path in tables}
    for root in (source, prepared):
        if root is None:
            continue
        for path in sorted(root.rglob("*")):
            if path.suffix in {".res", ".tres", ".tscn", ".spatlas", ".gd", ".gdshader", ".ctex"}:
                relative = path.relative_to(root)
                if relative in assets:
                    raise ValueError(f"Duplicate resource {relative}")
                assets[relative] = path

    for relative, path in sorted(assets.items()):
        content = path.read_bytes()
        if path in tables:
            table = json.loads(content)
            if not isinstance(table, dict) or not all(isinstance(value, str) for value in table.values()):
                raise ValueError(f"Expected a JSON string table in {path}")

        resource_path = (source.name + "/" + relative.as_posix()).encode("utf-8")
        entries.append((resource_path, len(data) - HEADER.size, len(content), hashlib.md5(content).digest()))
        data.extend(content)
        align(data, 16)

    directory_offset = len(data)
    data.extend(struct.pack("<I", len(entries)))
    for name, offset, size, checksum in entries:
        name_bytes = bytearray(name + b"\0")
        align(name_bytes, 4)
        data.extend(struct.pack("<I", len(name_bytes)))
        data.extend(name_bytes)
        data.extend(ENTRY.pack(offset, size, checksum, 0))

    # Godot 4.5 pack format v3 uses file offsets relative to file_base.
    HEADER.pack_into(data, 0, b"GDPC", 3, 4, 5, 1, 2, HEADER.size, directory_offset)
    output.write_bytes(data)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--prepared", type=Path)
    args = parser.parse_args()
    pack_resources(args.source, args.output, args.prepared)
