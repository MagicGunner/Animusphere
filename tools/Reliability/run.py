"""Run one new Desktop process per measurement. A guarded timeout is a measured result."""
import argparse
from pathlib import Path
import re
import subprocess

BASELINE = """
    D-2-10-on A-1-10-on B-1-10-on A-60-10-on B-48-10-on T-48-10-on A-8-10-on A-20-10-on
    A-48-10-on A-1-1-on A-1-3-on A-1-5-on A-1-10-off B-1-1-on B-1-3-on B-1-5-on B-1-10-off
    B-8-10-on-6000 B-20-10-on-6000 B-8-10-on B-20-10-on B-48-10-on-6000
""".split()

CANDIDATE = """
    D-2-10-on A-1-10-on B-1-10-on A-60-10-on B-48-10-on T-48-10-on B-48-10-on-6000 A-8-10-on
    A-20-10-on A-48-10-on B-8-10-on-6000 B-20-10-on-6000 A-1-1-on A-1-3-on A-1-5-on A-1-10-off
    B-1-1-on B-1-3-on B-1-5-on B-1-10-off A2-60-10-on B6-48-10-on B-8-10-on B-20-10-on A-1-1-off
    A-1-3-off A-1-5-off B-1-1-off B-1-3-off B-1-5-off A-8-10-off B-8-10-off B-8-3-on B-8-5-on
    B-8-1-on A-8-3-on A-8-5-on A-8-1-on A-8-10-fixed B-8-10-fixed D-3-10-on
""".split()

parser = argparse.ArgumentParser()
parser.add_argument("run", help="Name passed to build.py")
parser.add_argument("cases", nargs="+", help="baseline, candidate or individual cases such as A-60-10-on")
args = parser.parse_args()
if not re.fullmatch(r"[A-Za-z0-9-]+", args.run):
    parser.error("Invalid run name")
folder = Path(__file__).resolve().parents[2] / "artifacts" / args.run
exe = folder / "src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.exe"
specs = {"baseline": BASELINE, "candidate": CANDIDATE}.get(args.cases[0], args.cases) if len(args.cases) == 1 else args.cases
for spec in specs:
    if not re.fullmatch(r"(A2?|B6?|D|T)-[1-9]\d*-(1|3|5|10)-(on|off|fixed)(-[1-9]\d*)?", spec):
        parser.error("Invalid case " + spec)
    name, count, k, mode, *upper = spec.split("-")
    file = folder / (spec + ".json")
    if file.exists():
        raise FileExistsError(f"Refusing to overwrite {file}")
    print("Running", file, flush=True)
    subprocess.run([exe, "--bench", name, count, k, mode, file, *upper], cwd=folder, check=True)
