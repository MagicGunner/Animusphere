"""Replay in a fresh directory under artifacts. Requires Windows x64, Python 3.11, locked SDK, MATLAB and the pinned DLL."""
import argparse
import csv
import hashlib
import shutil
import subprocess
import zipfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[2]
PIN = "ab449cef8d05bb489df591d2e5b4e74571a793f5"
NATIVE = "c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50"


def git(repo, *args):
    return subprocess.check_output(["git", "-C", str(repo), *args], text=True).strip()


def archive(repo, dest, rev, *paths):
    file = dest.with_suffix(".zip")
    git(repo, "archive", "--format=zip", "--output", str(file), rev, *paths)
    with zipfile.ZipFile(file) as z:
        z.extractall(dest)


def prepare(out, native, upstream, rev):
    source = git(ROOT, "rev-parse", "--verify", rev + "^{commit}")
    dll = native / "animusphere_g3_abi_v1.dll"
    if hashlib.sha256(dll.read_bytes()).hexdigest() != NATIVE:
        raise RuntimeError("Frozen solver mismatch")
    out.mkdir(parents=True, exist_ok=False)
    (out / "source.txt").write_text(source + "\n" + PIN + "\n" + NATIVE + "\n", encoding="ascii")
    archive(upstream, out / "upstream", PIN)
    app = out / "app"
    archive(ROOT, app, source, "src", "experiments/G3/src", "docs/tasks/L/R33/reference",
            "Directory.Build.props", "Directory.Packages.props", "global.json", "NuGet.Config")
    with (out / "cases.csv").open("w", newline="", encoding="ascii") as file:
        writer = csv.writer(file)
        writer.writerow(["id", "section", "halfWave"])
        writer.writerow(["B303", "B", 303.219])
        for series, count, end in (("R", 48, 6000), ("B", 48, 10000), ("A", 60, 10000)):
            for i in range(count):
                a = 40 * (end/40) ** (i/(count-1))
                writer.writerow([f"{series}{i+1:02d}", "A" if series == "A" else "B", a])
        # Only measured abscissas from the A scan. No product result is used as a reference.
        for i, a in enumerate((HERE / "adaptive-mm.txt").read_text().splitlines(), 1):
            writer.writerow([f"F{i:02d}", "A", float(a)])
    project = app / "src/Animusphere.Desktop"
    shutil.copy2(HERE / "Actual.cs", project)
    subprocess.run(["dotnet", "restore", str(project), "--locked-mode", "-p:NuGetAudit=false"], cwd=app, check=True)
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "--no-restore",
                    "-p:CustomAfterMicrosoftCommonTargets=" + str(HERE / "Entry.targets")], cwd=app, check=True)
    target = project / "bin/Release/net10.0"
    folder = target / "native/win-x64"
    folder.mkdir(parents=True, exist_ok=True)
    for path in (dll, native / "native-manifest.json"):
        shutil.copy2(path, folder)
    subprocess.run([str(target / "Animusphere.Desktop.exe"), "--reference", str(out)], cwd=out, check=True)


def audit(out):
    base = HERE.as_posix().replace("'", "''")
    output = out.as_posix().replace("'", "''")
    subprocess.run(["matlab", "-wait", "-singleCompThread", "-batch",
                    f"addpath('{base}'); verify_roots('{output}')"], cwd=out, check=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("run")
    parser.add_argument("--revision", default="HEAD")
    parser.add_argument("--upstream", type=Path, default=Path("D:/00-Code/cufsm-git"))
    parser.add_argument("--native", type=Path)
    parser.add_argument("--audit-only", action="store_true")
    args = parser.parse_args()
    if not args.run or not all(c.isalnum() or c in "-_" for c in args.run):
        parser.error("Specify a simple run name")
    out = ROOT / "artifacts/reference" / args.run
    if not args.audit_only:
        if not args.native:
            parser.error("--native requires the frozen native/win-x64 directory")
        prepare(out, args.native.resolve(), args.upstream.resolve(), args.revision)
    audit(out)
