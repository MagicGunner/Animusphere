"""Read-only CUFSM inventory. Run with Python 3.10+ and Git, from any directory."""
import argparse
import hashlib
import subprocess
from collections import Counter, defaultdict
from pathlib import Path
import re

PIN = "ab449cef8d05bb489df591d2e5b4e74571a793f5"
OUT = Path(__file__).resolve().parent
parser = argparse.ArgumentParser()
parser.add_argument("source", type=Path)
parser.add_argument("--write", action="store_true", help="regenerate the three TSV inventories")
args = parser.parse_args()
root = args.source.resolve(strict=True)
if OUT.is_relative_to(root):
    raise SystemExit("Output must be outside CUFSM")
git = ["git", "--no-optional-locks", "-C", str(root)]
if subprocess.check_output(git + ["rev-parse", "HEAD"]).decode().strip() != PIN:
    raise SystemExit("Unexpected upstream revision")
tree = subprocess.check_output(git + ["ls-tree", "-rz", "--full-tree", PIN])
files = ["path\tbytes\tgit_blob\tsha256\tlicense_review"]
functions = ["path\tline\tdeclaration"]
names = defaultdict(list)
counts = Counter()
with subprocess.Popen(git + ["cat-file", "--batch"], stdin=subprocess.PIPE, stdout=subprocess.PIPE) as proc:
    for item in tree.rstrip(b"\0").split(b"\0"):
        meta, rawpath = item.split(b"\t")
        mode, kind, oid = meta.split()
        path = rawpath.decode("utf-8")
        if kind != b"blob" or mode not in (b"100644", b"100755"):
            raise SystemExit(path)
        proc.stdin.write(oid + b"\n")
        proc.stdin.flush()
        ident, kind, size = proc.stdout.readline().split()
        blob = proc.stdout.read(int(size))
        if ident != oid or proc.stdout.read(1) != b"\n":
            raise SystemExit("Invalid batch response")
        if hashlib.sha1(b"blob " + size + b"\0" + blob).hexdigest() != oid.decode():
            raise SystemExit("Invalid Git object")
        disk = (root / path).read_bytes()
        if disk == blob:
            counts["exact"] += 1
        elif b"\0" not in blob and disk.replace(b"\r\n", b"\n") == blob:
            counts["crlf_only"] += 1
        else:
            raise SystemExit("Working copy mismatch: " + path)
        review = "asset-hold"
        if path.endswith(".m"):
            review = "root-mit-review"
            names[Path(path).name.casefold()].append(path)
            lines = blob.decode("utf-8-sig", errors="replace").splitlines()
            found = False
            in_comment = False
            for line, raw in enumerate(lines, 1):
                if raw.strip() in ("%{", "%}"):
                    in_comment = raw.strip() == "%{"
                    continue
                if in_comment or not re.match(r"^\s*function\b", raw):
                    continue
                decl = raw.split("%", 1)[0].strip()
                idx = line
                while decl.endswith("...") and idx < len(lines):
                    decl = decl[:-3] + lines[idx].split("%", 1)[0].strip()
                    idx += 1
                # Record symbol only, not the upstream code or contacts.
                name = re.search(r"[\w.]+", decl.split("=", 1)[-1].removeprefix("function").strip())
                if not name:
                    raise SystemExit(f"Review declaration at {path}:{line}")
                functions.append(f"{path}\t{line}\t{name.group()}")
                found = True
            if not found:
                functions.append(f"{path}\t0\t[no-function-declaration]")
        if path == "helpers/findjobj.m":
            review = "individual-notice-hold"
        elif path.startswith("examples/2006_dsm_design_guide/"):
            review = "guide-hold"
        elif path == "LICENSE":
            review = "preserve"
            if (OUT.parent / "licenses" / "CUFSM-MIT.txt").read_bytes().replace(b"\r\n", b"\n") != blob:
                raise SystemExit("License copy mismatch")
        files.append(f"{path}\t{len(blob)}\t{oid.decode()}\t{hashlib.sha256(blob).hexdigest()}\t{review}")
    proc.stdin.close()
    if proc.wait():
        raise SystemExit("git cat-file failed")
duplicates = ["basename\tpath"] + [f"{k}\t{p}" for k in sorted(names) if len(names[k]) > 1 for p in names[k]]
for name, rows in [("snapshot", files), ("functions", functions), ("duplicates", duplicates)]:
    data = ("\n".join(rows) + "\n").encode()
    target = OUT / (name + ".tsv")
    if args.write:
        target.write_bytes(data)
    elif target.read_bytes() != data:
        raise SystemExit("Inventory mismatch: " + name)
    print(name, len(rows)-1, hashlib.sha256(data).hexdigest())
print(dict(counts), "m_files", sum(map(len, names.values())), "duplicate_groups", sum(len(v)>1 for v in names.values()))
