"""Generate a separate, explicitly managed Frent companion from one vetted Motion pin.

The original Unity fixture is also compiled unchanged. This script does not
rewrite or claim to execute any native Burst assertion from that fixture.
"""
import hashlib
import pathlib
import re
import sys


def require(condition, message):
    if not condition:
        raise SystemExit(message)


def checked_blob(path, expected):
    raw = path.read_bytes()
    actual = hashlib.sha1(b'blob ' + str(len(raw)).encode() + b'\0' + raw).hexdigest()
    require(actual == expected, f'Unexpected pinned source: {path}: {actual}')
    return raw


if len(sys.argv) != 3:
    raise SystemExit('usage: extract_fixture.py MOTION_ROOT DESTINATION')
root, destination = map(pathlib.Path, sys.argv[1:])
raw = checked_blob(root / 'Tl.Pack.Motion.Tests/MotionPackTests.cs',
                   '6b14cf53f25d2091360ec67411bb7aa725526b4d')
checked_blob(root / 'Tl.Pack.Motion.Tests/MotionLibraryBytes.cs',
             '9c81c57d8078b839e4af6c8d8c65be1d2695df27')
checked_blob(root / 'Tl.Pack.Motion/Motion.cs',
             'd342c74b673949e951f51aaf40a87d4e7a9e48e1')
require(hashlib.sha256(raw).hexdigest() ==
        '9008412c703968d8e43b8cce0fd017218df33a478946877e717d6180d72928a9',
        'Unexpected pinned fixture SHA-256')
lines = raw.decode().splitlines(keepends=True)
require(len(lines) > 390 and '[Test]' in lines[365], 'Unexpected fixture split')
# Keep the original job bodies, helpers, and first four math methods. The fifth,
# standalone-eligible timeline method still runs directly from the original file.
s = ''.join(lines[:365] + lines[-2:])
s = s.replace('public class MotionPackTests', 'public class MotionStandaloneManagedProbeTests')
for a, b in {
    'OppositeFiniteEndpointsGiveFiniteInteriorSamplesInNativeBurst': 'OppositeFiniteEndpointsGiveFiniteInteriorSamplesInStandaloneManagedJobs',
    'FiniteExtrapolationKeepsRepresentableLanesInManagedAndBurst': 'FiniteExtrapolationKeepsRepresentableLanesInStandaloneManagedJobs',
    'FiniteStepDeltaKeepsRepresentableLanesInManagedAndBurst': 'FiniteStepDeltaKeepsRepresentableLanesInStandaloneManagedJobs',
    'OrdinaryStepDeltasKeepOriginalBitsInManagedAndBurst': 'OrdinaryStepDeltasKeepOriginalBitsInStandaloneManagedJobs',
}.items():
    require(s.count(a) == 1, f'Unexpected method: {a}')
    s = s.replace(a, b)
native_guard = 'Assert.IsTrue(BurstCompiler.IsEnabled, "This test requires actual Burst execution.");'
require(s.count(native_guard) == 4, 'Unexpected native guard count')
s = s.replace(native_guard,
              'Assert.IsFalse(BurstCompiler.IsEnabled, "This separate standalone probe checks managed execution only, not Burst.");')
# A direct Execute followed by a no-op schedule would otherwise reuse the direct
# values and give a false green. The schedule must overwrite poisoned output.
s, n = re.subn(r'(?m)^(\s*)job\.Schedule\(\)\.Complete\(\);$',
              r'\1var direct = values.ToArray();\n\1Poison(values);\n\1job.Schedule().Complete();\n\1AssertManagedBits(direct, values);', s)
require(n == 3, 'Unexpected shared-output schedule count')
s, n = re.subn(r'Assert.AreEqual\(1f, values\[0\], "Native Burst sentinel\."\);',
              'Assert.AreEqual(0f, values[0], "Standalone scheduled managed sentinel.");', s)
require(n == 3, 'Unexpected shared-output sentinel count')
start = s.index('public void OrdinaryStepDeltasKeepOriginalBitsInStandaloneManagedJobs')
pre, tail = s[:start], s[start:]
tail = re.sub(r'\bnative\b', 'scheduled', tail)
tail = tail.replace('new OrdinaryStepDeltaJob { Values = scheduled, NegativeZero = negativeZero }.Schedule().Complete();',
                    'Poison(scheduled);\n            new OrdinaryStepDeltaJob { Values = scheduled, NegativeZero = negativeZero }.Schedule().Complete();')
tail = tail.replace('Assert.AreEqual(1f, scheduled[0], "Native Burst sentinel.");',
                    'Assert.AreEqual(0f, scheduled[0], "Standalone scheduled managed sentinel.");')
tail = tail.replace('"Burst case ', '"scheduled managed case ').replace('"cross-host case ', '"direct-vs-scheduled managed case ')
s = pre + tail
require(s.count('Standalone scheduled managed sentinel.') == 4 and 'Native Burst sentinel' not in s and 'Assert.IsTrue(BurstCompiler.IsEnabled' not in s,
        'Unexpected Burst-only assertion in the companion')
helpers = """        // This companion runs actual standalone jobs, not native Burst. Poison prevents
        // a scheduler no-op from returning a false green based on a previous direct Execute.
        static void Poison(NativeArray<float> values)
        {
            for (int i = 0; i < values.Length; i++)
                values[i] = BitConverter.Int32BitsToSingle(unchecked((int)0x7fc01234));
        }

        static void AssertManagedBits(float[] direct, NativeArray<float> scheduled)
        {
            Assert.AreEqual(direct.Length, scheduled.Length);
            for (int i = 0; i < direct.Length; i++)
                StepBits(direct[i], scheduled[i], "direct-vs-scheduled lane " + i);
        }

"""
marker = '        static void StepBits(float expected, float actual, string label)'
require(s.count(marker) == 1, 'Unexpected comparison helper count')
s = s.replace(marker, helpers + marker)
s = '// Standalone managed-only companion derived from exact MotionPackTests.cs blob 6b14cf53.\n// The original native Burst fixture and product code remain unchanged.\n' + s
result = s.encode()
actual = hashlib.sha256(result).hexdigest()
require(actual == '88f05f1826d0a6d35991f075706e40015223d028daa0b6e61514b1c2fc4bd2ef',
        f'Unexpected derived companion hash: {actual}')
destination.parent.mkdir(parents=True, exist_ok=True)
destination.write_bytes(result)
