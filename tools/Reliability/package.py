"""Seal only a new, locally published candidate after Make-Examples.ps1. Verify all bytes after extraction."""
from hashlib import sha256
from pathlib import Path
import json
import shutil
import sys
from zipfile import ZipFile, ZIP_DEFLATED

base = Path(sys.argv[1]).resolve()
name = "Animusphere-V1.0.1-Windows-x64"
app = base / name
archive = base / (name + "-Channel.zip")
unpack = base / "readback"
if archive.exists() or unpack.exists() or not (app / "SOURCE.txt").is_file():
    raise RuntimeError("Expected a fresh release folder with a source receipt")
checks = [json.loads(line) for line in (base / "evidence/commands.jsonl").read_text(encoding="utf-8-sig").splitlines()]
if not {"restore", "build", "test", "publish", "backend", "screenshots"} <= {c["name"] for c in checks if c["exit"] == 0}:
    raise RuntimeError("Missing release verification")
for case in ("圆角C200_纯弯", "卷边C型钢_纯压", "ST170_纯压", "ST170_纯弯", "ST170_等比例压弯"):
    if not (app / "examples" / (case + ".animusphere")).is_file():
        raise RuntimeError(case)
shutil.copyfile(Path(__file__).with_name("START.md"), app / "START.md")


def digest(file):
    return sha256(file.read_bytes()).hexdigest()


def inventory(folder):
    return {f.relative_to(folder).as_posix(): digest(f) for f in sorted(folder.rglob("*"))
            if f.is_file() and f != folder / "SHA256SUMS"}


manifest = inventory(app)
(app / "SHA256SUMS").write_text("".join(f"{h}  {p}\n" for p, h in manifest.items()), encoding="utf-8", newline="\n")
with ZipFile(archive, "x", ZIP_DEFLATED, compresslevel=6) as package:
    for path in [*manifest, "SHA256SUMS"]:
        package.write(app / path, path)
with ZipFile(archive) as package:
    if package.testzip() is not None:
        raise RuntimeError("ZIP CRC error")
    package.extractall(unpack)
if inventory(unpack) != manifest or digest(app / "SHA256SUMS") != digest(unpack / "SHA256SUMS"):
    raise RuntimeError("Readback hash mismatch")
line = f"{digest(archive)}  {archive.name}\n"
(base / (archive.name + ".sha256")).write_text(line, encoding="ascii")
print(len(manifest), archive.stat().st_size, line)
