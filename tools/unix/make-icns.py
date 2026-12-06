#!/usr/bin/env python3
"""Baut eine macOS-Symboldatei (.icns) aus PNG-Dateien: make-icns.py ziel.icns 128.png 256.png 512.png"""
import struct, sys
types = {128: b"ic07", 256: b"ic08", 512: b"ic09", 1024: b"ic10"}
out, pngs = sys.argv[1], sys.argv[2:]
chunks = b""
for p in pngs:
    data = open(p, "rb").read()
    w = struct.unpack(">I", data[16:20])[0]
    chunks += types[w] + struct.pack(">I", len(data) + 8) + data
open(out, "wb").write(b"icns" + struct.pack(">I", len(chunks) + 8) + chunks)
