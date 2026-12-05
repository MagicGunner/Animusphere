"""GR1 strict comparison. Run at repository root after Release build. --raw exports all observations."""
from fractions import Fraction
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

from compare_qz import (BLOCKED_K, KINDS, check, compare_modes, ilaver,
                        dggev, negative_controls, norm, np, qz, scipy)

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
            "--filter", "FullyQualifiedName~G.RefinedTests|FullyQualifiedName~G.RefinedFrozenTests",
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


def negative_modes(spec, ordered):
    # Negative roots are rejected by contract (no cluster id). Check signs,
    # absolute magnitudes and the corresponding spaces in increasing |lambda|.
    ref, modes = [], []
    cluster, previous = 0, 0
    for (kind, value, x, _), m in reversed(list(zip(spec, ordered))):
        if kind != "n":
            continue
        measured = -m["root"]
        if measured - previous > 1e-6 * measured:
            cluster += 1
        ref.append((-value, x))
        modes.append(dict(m, cluster=cluster))
        previous = measured
    return compare_modes(ref, modes)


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
        nmac, nangle = negative_modes(spec, ordered)
        mac = min((v for v in (mac, nmac) if v is not None), default=None)
        angle = max((v for v in (angle, nangle) if v is not None), default=None)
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


def dense_stress():
    # Same nonorthogonal congruence as DenseTinyCongruenceAndInputRankLoss.
    # The unreduced DGGEV result is diagnostic: beta itself is ill-conditioned.
    # A = 3 T^-1. Apply A in exact arithmetic to the supplied binary64 values.
    a = np.array([[2, 1], [1, -1]], dtype=object)
    raw_passed = True
    for power in (-52, -58):
        d = 2.**power
        k = np.array([[2., -1.], [-1., 5.]])
        g = np.array([[1+d, 1-2*d], [1-2*d, 1+4*d]])
        kk, gg = (np.asarray(a @ np.vectorize(Fraction)(m) @ a.T, dtype=float) for m in (k, g))
        check(np.array_equal(kk, 9*np.eye(2)) and
              np.array_equal(gg, np.diag([9, 9*d if power == -52 else 0])), "Congruence failed")
        for label, u, v in [("raw", k, g), ("exact_congruence", kk, gg)]:
            ar, ai, beta, _, vr, _, info = dggev(u, v, compute_vl=0, compute_vr=1)
            check(info == 0 and not ai.any() and np.all(ar != 0), "Invalid stress QZ")
            j = np.argmin(np.abs(beta/ar))
            rel = abs(ar[j]/beta[j]*d-1) if power == -52 and beta[j] else None
            good = (rel is not None and rel <= 0.001) if power == -52 else beta[j] == 0
            x = vr[:, j] if label == "raw" else np.asarray(a.T @ vr[:, j], dtype=float)
            r = norm(beta[j]*(k @ x) - ar[j]*(g @ x)) / ((abs(beta[j])*norm(k)+abs(ar[j])*norm(g))*norm(x))
            print(f"stress 2^{power} {label} alpha={ar[j]:.16g} beta={beta[j]:.16g} "
                  f"r={r:.5g} relAnalytic={rel} {'Passed' if good else 'Failed'}")
            if label == "raw":
                raw_passed &= good and r <= 1e-8
            else:
                check(good and r <= 1e-8, "Reduced QZ failed analytic stress comparison")
    return raw_passed


def main():
    negative_controls()
    raw_passed = dense_stress()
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
            old = rows[name, "G1"]
            compare(old, k, g, spec, roots, vectors, True)
            before, after = (sorted(r["candidates"], key=lambda m: m["root"]) for r in (old, row))
            for rank, (u, v) in enumerate(zip(before, after), 1):
                if u["kind"] == "RejectedResidualTooHigh":
                    print(name, f"GR1 recovered rank={rank} lambda={v['root']:.12g} r={v['residual']:.6g}")
        compare(row, k, g, spec, roots, vectors, False)
    print("GR1: 10 constructed spectra (4 exhausted), 4 unsafe K refusals, 9 strict frozen spectra.")
    if not raw_passed:
        print("Failed: supplementary raw DGGEV vs analytic dense stress. See exact congruence above.")
        if "--require-raw-stress" in sys.argv:
            sys.exit(1)


if __name__ == "__main__":
    main()
