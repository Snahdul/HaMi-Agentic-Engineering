"""Black-box acceptance of the generated application and packaged contracts.
Run with an isolated work directory and an explicit trusted NuGet configuration.
No semantic or real-provider evaluation is performed.
"""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import time

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--dotnet', required=True)
parser.add_argument('--app', type=Path, required=True)
parser.add_argument('--work', type=Path, required=True)
parser.add_argument('--nuget-config', type=Path, required=True)
args = parser.parse_args()
app = args.app.resolve()
work = args.work.resolve()
work.mkdir(parents=True, exist_ok=False)
fixture = Path(__file__).resolve().parent
binary_hash = hashlib.sha256(app.read_bytes()).hexdigest()
empty = work / 'empty'
empty.mkdir()
definitions = work / 'definitions'
definitions.mkdir()
(definitions / 'knowledge.yaml').write_text('kind: Prompt\nname: knowledge\ndescription: Explains concepts for the acceptance test.\ninstructions: Answer with NATIVE_INSTRUCTION.\n', encoding='utf-8')


def run(case, directory, responses, expected, *, input_text=None, allow=None, module=None, exit_code=0):
    script = work / (case + '.json')
    script.write_text(json.dumps(responses), encoding='utf-8')
    command = [args.dotnet, str(app), '--OfflineResponses', str(script), '--DefinitionsDirectory', str(directory)]
    if input_text is None:
        command += ['--ListOnly', 'true']
    else:
        command += ['--Input', input_text]
    if allow:
        command += ['--AllowedCapabilities:0', allow]
    if module:
        command += ['--TrustedModulePaths:0', str(module), '--FixturePrefix', 'WEATHER_DUMMY']
    result = subprocess.run(command, cwd=work, capture_output=True, text=True, encoding='utf-8', timeout=60)
    (work / (case + '.log')).write_text(result.stdout + '\n' + result.stderr, encoding='utf-8')
    lines = result.stdout.splitlines()
    print(case, result.returncode, result.stdout, result.stderr, flush=True)
    assert result.returncode == exit_code, (case, result.returncode)
    assert all(line in lines for line in expected), (case, expected, lines)
    assert hashlib.sha256(app.read_bytes()).hexdigest() == binary_hash
    return lines


def recognition(goal):
    return {'Structured': True, 'ExpectedUser': goal, 'Response': json.dumps({'recognized': True, 'goal': goal})}


def matching(*ids):
    return {'Structured': True, 'Response': json.dumps({'suitableCandidates': ids})}


# RED on RC.1: that executable ignores the external source and has fixed dummy agents.
run('empty', empty, [], ['OFFER=', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'])
run('knowledge', definitions, [], ['OFFER=knowledge', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'])
# Compile the module independently against the packaged contract (not a project reference).
module_dir = work / 'module'
module_dir.mkdir()
for name in ('AcceptanceModule.csproj', 'WeatherModule.cs'):
    (module_dir / name).write_bytes((fixture / name).read_bytes())
project = module_dir / 'AcceptanceModule.csproj'
for command in ([args.dotnet, 'restore', str(project), '--configfile', str(args.nuget_config.resolve()), '-p:NuGetAudit=false'],
                [args.dotnet, 'restore', str(project), '--locked-mode', '--configfile', str(args.nuget_config.resolve()), '-p:NuGetAudit=false'],
                [args.dotnet, 'build', str(project), '-c', 'Release', '--no-restore', '-p:TreatWarningsAsErrors=true']):
    subprocess.run(command, cwd=module_dir, check=True, timeout=120)
module = module_dir / 'bin/Release/net11.0/AcceptanceModule.dll'
run('both', definitions, [], ['OFFER=knowledge,weather', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'], module=module)
run('prompt', definitions, [recognition('Explain a concept.'), matching('knowledge'), {'Structured': False, 'ExpectedUser': 'Explain a concept.', 'ExpectedInstructions': 'NATIVE_INSTRUCTION', 'Response': 'NATIVE_DUMMY'}], ['OFFER=knowledge', 'COMPOSITION_CALLS=0', 'RESULT=ExecutionCompleted', 'OUTPUT=NATIVE_DUMMY', 'MODEL_FIXTURE_CALLS=3'], input_text='Explain a concept.', allow='knowledge')
start = time.time_ns() // 100 + 621355968000000000
lines = run('module', definitions, [recognition('Return synthetic weather test value.'), matching('weather')], ['OFFER=knowledge,weather', 'COMPOSITION_CALLS=0', 'RESULT=ExecutionCompleted', 'MODEL_FIXTURE_CALLS=2'], input_text='Return synthetic weather test value.', allow='weather', module=module)
value = next(line for line in lines if line.startswith('OUTPUT=WEATHER_DUMMY:1:'))
assert start <= int(value.split(':')[-1]) <= time.time_ns() // 100 + 621355968000000000
run('removed', definitions, [], ['OFFER=knowledge', 'COMPOSITION_CALLS=0', 'MODEL_FIXTURE_CALLS=0'])
run('unsupported', definitions, [recognition('Write a C# test.'), matching()], ['OFFER=knowledge', 'RESULT=NoSuitableRoute', 'MODEL_FIXTURE_CALLS=2'], input_text='Write a C# test.', allow='knowledge')
run('denied', definitions, [recognition('Explain a concept.'), matching('knowledge')], ['RESULT=ExecutionDenied', 'MODEL_FIXTURE_CALLS=2'], input_text='Explain a concept.')
(definitions / 'invalid.yaml').write_text('kind: Prompt\nname: knowledge\ndescription: duplicate\ninstructions: duplicate\n', encoding='utf-8')
lines = run('invalid', definitions, [], ['COMPOSITION=AgentCompositionFailed', 'COMPOSITION_CALLS=0'], exit_code=2)
assert not any(line.startswith('OFFER=') for line in lines)
print('HOST_SHA256=' + binary_hash)
print('MODULE_SHA256=' + hashlib.sha256(module.read_bytes()).hexdigest())
print('M3_TEMPLATE_ACCEPTANCE_PASS')
