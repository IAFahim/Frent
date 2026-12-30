import hashlib
import pathlib
import sys

root, destination = map(pathlib.Path, sys.argv[1:])
source = root / 'packages/com.sv.columns.entities/Samples~/Arena/Tests/ArenaSampleTests.cs'
raw = source.read_bytes()
assert hashlib.sha1(b'blob ' + str(len(raw)).encode() + b'\0' + raw).hexdigest() == 'ba49787657bb4f777edccaf98bab23e310aea17f'
lines = raw.splitlines(keepends=True)
assert len(lines) == 222
isolated = b''.join(lines[:6] + lines[7:164] + lines[220:222])
assert hashlib.sha256(isolated).hexdigest() == '1c966202106d279e3df276cadd837c804621d872c149d26d3571a8d7a1a2e04d'
destination.parent.mkdir(parents=True, exist_ok=True)
destination.write_bytes(isolated)
