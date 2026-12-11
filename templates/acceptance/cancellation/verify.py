"""Install the exact template and run independent cancellation and M3 oracles."""
import argparse
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--dotnet", required=True)
parser.add_argument("--template", required=True, type=Path)
parser.add_argument("--work", required=True, type=Path)
parser.add_argument("--nuget-config", required=True, type=Path)
args = parser.parse_args()
work = args.work.resolve()
work.mkdir(parents=True, exist_ok=False)
fixture = Path(__file__).resolve().parent
template = args.template.resolve()
config = args.nuget_config.resolve()
dotnet = shutil.which(args.dotnet) or str(Path(args.dotnet).resolve())
evidence = work / "evidence"
evidence.mkdir()
with zipfile.ZipFile(template) as package:
    expected = {name: package.read("content/" + name)
                for name in ("global.json", "packages.lock.json", "Directory.Packages.props")}
(work / "global.json").write_bytes(expected["global.json"])
for name in ("probe", "module", "signal-fixture"):
    shutil.copytree(fixture / name, work / name, ignore=shutil.ignore_patterns("bin", "obj"))
shutil.copyfile(fixture / "verify-signals.py", work / "verify-signals.py")
env = dict(os.environ, DOTNET_CLI_HOME=str(work / "cli"), NUGET_PACKAGES=str(work / "cache"),
           NUGET_HTTP_CACHE_PATH=str(work / "http-cache"), DOTNET_NOLOGO="1",
           DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE="true",
           DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_SKIP_FIRST_TIME_EXPERIENCE="1",
           MSBUILDDISABLENODEREUSE="1", NUGET_CERT_REVOCATION_MODE="offline")

def run(name, command):
    proc = subprocess.run(command, cwd=work, env=env, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace", timeout=180)
    (evidence / (name + ".log")).write_text(proc.stdout, encoding="utf-8")
    print(proc.stdout, end="", flush=True)
    if proc.returncode:
        raise RuntimeError(f"{name} exited {proc.returncode}")
    return proc.stdout

def verify_content():
    for name, value in expected.items():
        assert (work / "generated" / name).read_bytes() == value, name
    for name in ("probe", "module", "signal-fixture"):
        assert (work / name / "packages.lock.json").read_bytes() == (fixture / name / "packages.lock.json").read_bytes()

run("sdk", [dotnet, "--version"])
run("install", [dotnet, "new", "install", str(template)])
run("generate", [dotnet, "new", "hami-agentic", "-n", "Generated", "-o", "generated"])
verify_content()
for project in ("generated/Generated.csproj", "module/CancellationModule.csproj", "probe/Probe.csproj"):
    tag = project.split("/")[0]
    run(tag + "-restore", [dotnet, "restore", project, "--configfile", str(config),
                           "--locked-mode", "--no-http-cache", "-p:NuGetAudit=false", "-warnaserror"])
    run(tag + "-build", [dotnet, "build", project, "-c", "Release", "--no-restore",
                         "--disable-build-servers", "-warnaserror"])
app = work / "generated/bin/Release/net11.0/Generated.dll"
module = work / "module/bin/Release/net11.0/CancellationModule.dll"
probe = work / "probe/bin/Release/net11.0/Probe.dll"
for name in ("Generated.dll", "HaMi.Agentic.dll", "HaMi.Agentic.Maf.dll", "Microsoft.Extensions.AI.Abstractions.dll"):
    assert (app.parent / name).read_bytes() == (probe.parent / name).read_bytes(), name
out = run("cancellation", [dotnet, str(probe), str(work / "results"), str(module)])
assert "C-FIXTURE-NATIVE-HOSTSTOP=PASS" in out and "FAILURES=0" in out
assert sum(line.startswith("C") and "=PASS" in line for line in out.splitlines()) == 13
out = run("m3", [sys.executable, str(fixture.parent / "verify.py"), "--dotnet", dotnet,
                 "--app", str(app), "--work", str(work / "m3"), "--nuget-config", str(config)])
assert "M3_TEMPLATE_ACCEPTANCE_PASS" in out
if sys.platform.startswith("linux"):
    p = "signal-fixture/SignalModule.csproj"
    run("signal-restore", [dotnet, "restore", p, "--configfile", str(config), "--locked-mode",
                           "--no-http-cache", "-p:NuGetAudit=false", "-warnaserror"])
    run("signal-build", [dotnet, "build", p, "-c", "Release", "--no-restore", "--disable-build-servers", "-warnaserror"])
    out = run("signals", [sys.executable, str(work / "verify-signals.py"), dotnet])
    assert "CLI_SIGINT=PASS" in out and "CLI_SIGTERM=PASS" in out
else:
    print("POSIX_SIGNAL_CASES=NOT_APPLICABLE")
verify_content()
print("TEMPLATE_SHA256=" + hashlib.sha256(template.read_bytes()).hexdigest())
print("HOST_SHA256=" + hashlib.sha256(app.read_bytes()).hexdigest())
print("CANCELLATION_TEMPLATE_ACCEPTANCE_PASS")
