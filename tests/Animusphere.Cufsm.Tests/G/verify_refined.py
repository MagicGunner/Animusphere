"""GR1 strict comparison. Run at repository root after Release build. --raw exports all observations."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

from compare_qz import (BLOCKED_K, KINDS, check, compare_modes, ilaver,
                        negative_controls, norm, np, qz, scipy)

FIX = Path("benchmarks/fixtures")
OFF = FIX / "official_batchcufsm5"
SUITE = FIX / "derived_small_suite"
MANIFEST = {f["path"]: f for f in json.loads((FIX / "manifest.json").read_bytes())["files"]}
FROZEN = {f"len_{i:03}": "p"*76 for i in [1, 20, 29, 55, 100]}
FROZEN.update(cc_135="p"*120, sc_135="p"*120, bend_5="n"*20+"p"*20, bend_30="n"*20+"p"*20)
LABELS = {"p": "AcceptedPositiveReal", "n": "RejectedNegative",
          "z": "RejectedZeroOrNearZero", "i": "RejectedNonFinite"}


def read(path):
    data = path.read_bytes()
    entry = MANIFEST[path.relative_to(FIX).as_posix()]
    check(len(data) == entry["bytes"] and hashlib.sha256(data).hexdigest() == entry["sha256"], str(path))
    return data


def frozen(name, n):
    vectors = []
    if name.startswith("len_"):
        path = OFF / "probes" / name
        data = json.loads(read(path / "probe.json"))
        roots = data["filteredLoadFactors"]
        shapes = np.frombuffer(read(OFF / "shapes.bin"), dtype="<f8").reshape(100, 10, 76)
        vectors = shapes[int(name[-3:]) - 1]
    elif name.startswith("bend_"):
        path = SUITE
        cases = json.loads(read(SUITE / "pure_bending_indefinite.json"))["cases"]
        data, = [c for c in cases if c["halfWavelength"] == int(name[5:])]
        roots = data["fullQzTop10Positive"]
    else:
        path = SUITE
        cases = json.loads(read(SUITE / "bc_multiterm.json"))["cases"]
        data, = [c for c in cases if c["subcaseId"] == name]
        roots = data["loadFactors"]
        vectors = [data["mode1Vector"]]
    k, g = (np.frombuffer(read(path / data["matrixFiles"][key]), dtype="<f8").reshape(n, n, order="F")
            for key in ("K", "Kg"))
    return k, g, roots, vectors


def observations():
    args = ["dotnet", "test", "tests/Animusphere.Cufsm.Tests", "-c", "Release", "--no-build",
            "--filter", "FullyQualifiedName~G.RefinedTests.ConstructedPencil|FullyQualifiedName~G.RefinedFrozenTests",
            "--logger", "console;verbosity=detailed"]
    run = subprocess.run(args, env={**os.environ, "ANIMUSPHERE_GR_EXPORT": "1"}, stdout=subprocess.PIPE, check=True)
    rows = {}
    for line in run.stdout.splitlines():
        for prefix in (b"PENCIL ", b"FROZEN "):
            if prefix + b"{" not in line:
                continue
            row = json.loads(line.split(prefix, 1)[1])
            key = row["name"], row.get("backend", "GR1")
            check(key not in rows, f"Duplicate {key}")
            rows[key] = row
    expected = {(name, "GR1") for name in KINDS} | {(name, "G1") for name in FROZEN}
    check(rows.keys() == expected, "Missing or unexpected test records")
    return rows


def compare(row, k, g, spec, matlab, vectors, legacy):
    name, n, count = row["name"], row["n"], row["count"]
    observed = row["candidates"]
    if "--raw" in sys.argv:
        print(json.dumps(row))
    if name in BLOCKED_K:
        check(not observed and not row["selected"] and row["status"] == "Failed", "Unsafe K published")
        print(name, "K refused", KINDS[name])
        return
    check(len(observed) == n, "Missing or extra candidates")
    ordered = sorted(observed, key=lambda m: m["root"] if m["root"] is not None else np.inf)
    spec = sorted(spec, key=lambda s: s[1] if s[1] is not None else np.inf)
    errors, residuals, positives, ref = [], [], [], []
    for rank, ((kind, value, x, _), m) in enumerate(zip(spec, ordered), 1):
        root = m["root"]
        if not legacy:
            check(m["kind"] == LABELS[kind], "Wrong disposition")
        if kind == "i":
            check(root is None, "Missing infinite root")
            if name == "Unloaded":
                check(m["residual"] is None, "Undefined infinite residual")
                continue
        else:
            check(root is not None, "Missing finite root")
            errors.append(abs(root - value) / abs(value))
        if kind == "p":
            positives.append(m)
            ref.append((value, x))
        residuals.append(m["residual"])
        if legacy and m["vector"] is None:
            print(name, f"G1 rejected rank={rank} lambda={root:.12g} r={m['residual']:.6g}")
            continue
        v = np.array(m["vector"])
        a, b = (1, 0) if kind == "i" else (root, 1)
        r = norm(b*(k @ v) - a*(g @ v)) / ((abs(b)*norm(k) + abs(a)*norm(g))*norm(v))
        check(abs(r - m["residual"]) <= 1e-14 and abs(norm(v) - 1) <= 1e-12, "Residual or vector mismatch")
        residuals.append(r)
    err = max(errors, default=None)
    res = max(residuals, default=None)
    qr = max((r for _, _, _, r in spec if r is not None), default=None)
    mat = max((abs(m["root"]/v - 1) for m, v in zip(positives, matlab)), default=None)
    qmat = max((abs(x[0]/v - 1) for x, v in zip(ref, matlab)), default=None)
    mac = angle = mmac = None
    if not legacy or row["status"] == "Completed":
        mac, angle = compare_modes(ref, positives)
        if len(vectors):
            mmac, _ = compare_modes(list(zip(matlab, vectors)), positives[:len(vectors)])
        if not legacy:
            check(err is None or err <= 0.001, "QZ mismatch")
            check(res is None or res <= 1e-8, "Original residual")
            check(mat is None or (len(matlab) == count and max(mat, qmat) <= 0.001), "MATLAB mismatch")
            end = min(count, len(positives))
            while 0 < end < len(positives) and positives[end]["cluster"] == positives[end-1]["cluster"]:
                end += 1
            check(row["selected"] == [x["root"] for x in positives[:end]], "Wrong prefix or broken cluster")
            check(row["missing"] == max(0, count-end) and
                  row["status"] == ("Completed" if end >= count else "Failed"), "Wrong solve status")
    metrics = [err, res, qr, mat, qmat, 1-mac if mac is not None else None, angle,
               1-mmac if mmac is not None else None, row.get("ms"), row.get("bytes")]
    valid = sum(m["kind"] == LABELS["p"] for m in observed)
    matched = sum(kind == "p" and m["kind"] == LABELS["p"] and
                  abs(m["root"]/v - 1) <= 0.001 for (kind, v, _, _), m in zip(spec, ordered))
    print(name, "G1" if legacy else "GR1", row["status"], valid, len(row["selected"]),
          row["missing"], len(ref)-matched, valid-matched, *("-" if v is None else f"{v:.8g}" for v in metrics))


def main():
    negative_controls()
    print("Python", sys.version.split()[0], "SciPy", scipy.__version__, "NumPy", np.__version__, "LAPACK", ilaver())
    KINDS.update(FROZEN)
    rows = observations()
    print("name backend status validP selected gap lostP extraP relQZ r rQZ relMAT QZvsMAT 1-MAC angle 1-MACmat ms bytes")
    for name in sorted(KINDS):
        row = rows[name, "GR1"]
        n = row["n"]
        if name in FROZEN:
            k, g, roots, vectors = frozen(name, n)
        else:
            k, g = (np.array(row[key]).reshape(n, n) for key in ("k", "g"))
            roots, vectors = [], []
        spec = qz(k, g, name)
        if name in FROZEN:
            compare(rows[name, "G1"], k, g, spec, roots, vectors, True)
        compare(row, k, g, spec, roots, vectors, False)
    print("GR1: 10 constructed spectra (4 exhausted), 4 unsafe K refusals, 9 strict frozen spectra.")


if __name__ == "__main__":
    main()
