"""Create a framework-dependent Windows x64 internal verification bundle."""
import csv
import hashlib
import io
import sys
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile

evidence = Path(sys.argv[1]).resolve()
notices = Path(sys.argv[2]).resolve(strict=True)
doc = Path(__file__).resolve().parent
repo = doc.parents[3]
archive = evidence / "General-Core-win-x64.zip"
files = {}
for path in (evidence / "host").rglob("*"):
    if not path.is_file() or path.suffix in (".pdb", ".xml"):
        continue
    relative = path.relative_to(evidence).as_posix()
    if relative.startswith("host/runtimes/") and not relative.startswith("host/runtimes/win-x64/"):
        continue
    files[relative] = path
for path in (evidence / "examples").glob("*.animusphere"):
    files["examples/" + path.name] = path
for path in notices.rglob("*"):
    if path.is_file():
        files["notices/" + path.relative_to(notices).as_posix()] = path
files["notices/CUFSM-MIT.txt"] = repo / "reference/licenses/CUFSM-MIT.txt"
files["samples.csv"] = doc / "samples.csv"
files["METHOD.md"] = doc / "METHOD.md"
files["projects.csv"] = evidence / "projects.csv"
assert len(list((evidence / "examples").glob("*.animusphere"))) == 8
manifest = io.StringIO()
writer = csv.writer(manifest)
writer.writerow(["path","bytes","sha256"])
with ZipFile(archive, "x", compression=ZIP_DEFLATED, compresslevel=4) as bundle:
    for name, path in sorted(files.items()):
        data = path.read_bytes()
        writer.writerow([name,len(data),hashlib.sha256(data).hexdigest()])
        bundle.writestr(name,data)
    bundle.writestr("files.csv",manifest.getvalue())
    bundle.writestr("README.txt",
        "K2-GENERAL-CORE Windows x64 internal verification host. Requires .NET 10 x64 runtime.\n"
        "For a controlled batch in PowerShell, create a new output directory, then run\n"
        "  New-Item -ItemType Directory actual\n"
        "  Start-Process ./host/Animusphere.Desktop.exe -ArgumentList 'samples.csv','actual' -WorkingDirectory (Get-Location) -Wait -WindowStyle Hidden\n"
        "The eight input projects open in the desktop editor. Ordinary desktop calculation uses the existing signed domains.\n"
        "See METHOD.md in the source checkout for independent CUFSM replay. P3/B signs release scope.\n")
with ZipFile(archive) as bundle:
    for row in csv.DictReader(io.StringIO(bundle.read("files.csv").decode())):
        data = bundle.read(row["path"])
        assert len(data) == int(row["bytes"]) and hashlib.sha256(data).hexdigest() == row["sha256"]
print(archive.name, hashlib.sha256(archive.read_bytes()).hexdigest())
