"""Fail closed on unexpected diagnostics or missing/extra Motion tests."""
import pathlib
import re
import sys
import xml.etree.ElementTree as ET


def require(condition, message):
    if not condition:
        raise SystemExit(message)


if len(sys.argv) != 3 or sys.argv[1] not in ('build', 'trx'):
    raise SystemExit('usage: verify_run.py build|trx PATH')
mode, path = sys.argv[1], pathlib.Path(sys.argv[2])
if mode == 'build':
    # This exact raw, accepted upstream analyzer emits CS0649 for the generated
    # AutoFused.Skip field. Nothing else may use the warning exception.
    log = path.read_text()
    warnings = [line for line in log.splitlines()
                if re.search(r'\bwarning(?: [A-Z]+\d+)?\s*:', line)]
    known = re.compile(r'TlUnity\.AutoFused\.g\.cs\(12,14\): warning CS0649: Field \'TimelineJobs\.Fused\.Skip\' is never assigned to, and will always have its default value 0 \[.*MotionProduct\.csproj\]$')
    require(bool(warnings) and all(known.search(line.strip()) for line in warnings),
            f'Missing known diagnostic, or unexpected warning: {warnings}')
    require(re.findall(r'(?m)^\s*(\d+) Warning\(s\)\s*$', log)[-1:] == ['1'],
            'Expected exactly one build warning in the fresh accepted-pin Motion build')
    print('Known upstream raw-generator CS0649 is visible; no other warning accepted.')
else:
    root = ET.parse(path).getroot()
    cases = root.findall('.//{*}UnitTestResult')
    counters = root.find('.//{*}Counters')
    require(counters is not None, 'Missing test counters')
    require(all(counters.get(k) == v for k, v in {
        'total': '10', 'executed': '10', 'passed': '10', 'failed': '0', 'notExecuted': '0'
    }.items()), f'Unexpected counters: {counters.attrib}')
    require(len(cases) == 10 and all(x.get('outcome') == 'Passed' for x in cases),
            'Expected ten passing standalone cases')
    names = {'ThreeLoopingObjectsGiveTheDotNetHashAndAllocateNothingWarm',
             'FiniteStepDeltaKeepsRepresentableLanesInStandaloneManagedJobs',
             'OrdinaryStepDeltasKeepOriginalBitsInStandaloneManagedJobs'}
    names.update(f'OppositeFiniteEndpointsGiveFiniteInteriorSamplesInStandaloneManagedJobs({w})'
                 for w in ('0.25f', '0.5f', '0.75f'))
    names.update(f'FiniteExtrapolationKeepsRepresentableLanesInStandaloneManagedJobs({w},{sign})'
                 for w in ('2.0f', '-2.0f') for sign in ('1', '-1'))
    actual = {x.get('testName') for x in cases}
    require(actual == names, f'Unexpected standalone test selection: {actual}')
    print('Original Motion timeline test + nine managed direct/scheduled controls passed.')
