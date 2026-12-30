import hashlib
import pathlib
import sys

if len(sys.argv) not in (3, 4):
    raise SystemExit('usage: extract_fixture.py SV_ROOT DESTINATION [legacy|asmdef]')
root, destination = map(pathlib.Path, sys.argv[1:3])
layout = sys.argv[3] if len(sys.argv) == 4 else 'legacy'
profiles = {
    'legacy': ('ba49787657bb4f777edccaf98bab23e310aea17f',
               '1c966202106d279e3df276cadd837c804621d872c149d26d3571a8d7a1a2e04d',
               'Tests/Packs~/arena.json'),
    'asmdef': ('11dd306ce1b8bebc921b5350e3e19a632b5523a0',
               'e71ba1d64eb4d1425c77f283d3bfaf7ffbaf3aa1cb7c14a47918d3414cf6f589',
               'Packs~/arena.json'),
}
if layout not in profiles:
    raise SystemExit(f'unknown SV layout: {layout}')
raw_sha, extracted_sha, pack_rel = profiles[layout]
sample = root / 'packages/com.sv.columns.entities/Samples~/Arena'
source = sample / 'Tests/ArenaSampleTests.cs'

def git_blob_sha(raw):
    return hashlib.sha1(b'blob ' + str(len(raw)).encode() + b'\0' + raw).hexdigest()

raw = source.read_bytes()
assert git_blob_sha(raw) == raw_sha
assert git_blob_sha((sample / 'ArenaSystems.cs').read_bytes()) == '0d06c130e0c00bca731f95d512140b9c6a0d4c89'
assert git_blob_sha((root / 'packages/com.sv.columns' / pack_rel).read_bytes()) == 'eaf1b2ffc70ebe7044f6c98ef96892c9207d9064'
lines = raw.splitlines(keepends=True)
assert len(lines) == 222
isolated = b''.join(lines[:6] + lines[7:164] + lines[220:222])
assert hashlib.sha256(isolated).hexdigest() == extracted_sha
destination.parent.mkdir(parents=True, exist_ok=True)
destination.write_bytes(isolated)
