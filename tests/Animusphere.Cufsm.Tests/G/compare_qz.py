"""G1 independent full-pencil check. Run from the repo root after Release build."""
import json
import subprocess
import sys
from itertools import groupby

try:
    import numpy as np
    import scipy
    from scipy.linalg import norm, subspace_angles
    from scipy.linalg.lapack import dggev, ilaver
except (ImportError, OSError) as exc:
    sys.exit(f"Blocked: independent DGGEV unavailable ({exc})")

# Independent expectations from the diagonal congruence or the 2x2 determinant.
# p positive above floor, n negative, z zero/floor, i infinite, c complex.
KINDS = {
    "Mixed": "nppp", "Singular": "inpp", "Repeated": "pppp", "Near": "pppp",
    "Truncation": "nnpp", "Short": "np", "Tension": "nn", "Unloaded": "ii",
    "Floor": "zz", "TinyMu": "pp", "Zero": "pz", "Complex": "cc",
    "IndefiniteK": "np", "SmallPivot": "pp",
}
BLOCKED_K = {"Zero", "Complex", "IndefiniteK", "SmallPivot"}


def check(condition, reason):
    if not condition:
        raise ValueError(reason)


def qz(k, g, name):
    ar, ai, beta, _, vr, _, info = dggev(k, g, compute_vl=0, compute_vr=1)
    check(info == 0 and len(beta) == len(k), "DGGEV failed")
    spectrum = []
    for j, (a, b) in enumerate(zip(ar + 1j * ai, beta)):
        check(np.isfinite(a) and np.isfinite(b) and (a != 0 or b != 0), "Invalid homogeneous root")
        vector = vr[:, j]
        if ai[j] > 0:
            vector = vr[:, j] + 1j * vr[:, j + 1]
        elif ai[j] < 0:
            vector = vr[:, j - 1] - 1j * vr[:, j]
        denominator = (abs(b) * norm(k) + abs(a) * norm(g)) * norm(vector)
        # The all-zero Kg has only infinite roots and an undefined normalized residual.
        residual = norm(b * (k @ vector) - a * (g @ vector)) / denominator if denominator else None
        check((residual is None and name == "Unloaded") or
              (residual is not None and residual <= 1e-8), "QZ residual")
        if b == 0:
            kind, root = "i", None
        elif ai[j] != 0:
            kind, root = "c", a / b
        else:
            root = ar[j] / b
            kind = "p" if root > 1e-12 else "n" if root < 0 else "z"
        if "--raw" in sys.argv:
            print(name, j, "alpha", a, "beta", b, "lambda", root, "r", residual, "v", vector.tolist())
        spectrum.append((kind, root, vector, residual))
    check("".join(sorted(x[0] for x in spectrum)) == KINDS[name], f"{name}: unexpected QZ spectrum")
    return spectrum


def compare_modes(reference, measured):
    check(len(reference) == len(measured), "Missing or extra modes")
    groups = []
    for index, (root, vector) in enumerate(reference):
        if index == 0 or root - reference[index - 1][0] > 1e-6 * root:
            groups.append([])
        check(measured[index]["cluster"] == len(groups), "Cluster dimension or boundary")
        groups[-1].append((vector, measured[index]["vector"]))
    mac, angles = [], []
    for pairs in groups:
        x, y = (np.column_stack(v) for v in zip(*pairs))
        check(np.linalg.matrix_rank(x) == np.linalg.matrix_rank(y) == len(pairs), "Deficient modal rank")
        if len(pairs) == 1:
            score = float((np.vdot(x, y) / (norm(x) * norm(y))) ** 2)
            check(score >= 0.999, "Isolated MAC")
            mac.append(score)
        else:
            angle = max(subspace_angles(x, y))
            check(angle <= 1e-6, "Subspace angle")
            angles.append(angle)
    return min(mac, default=None), max(angles, default=None)


def compare(row):
    name, n = row["name"], row["n"]
    k, g = (np.array(row[key], dtype=float).reshape(n, n) for key in ("k", "g"))
    spec = qz(k, g, name)
    qr = max((r for _, _, _, r in spec if r is not None), default=None)
    observed = row["candidates"]
    roots = sorted((x for x in observed if x["residual"] is not None), key=lambda x: x["root"])
    errors, residuals = [], []
    mac = angle = None
    if name in BLOCKED_K:
        check(not observed and row["status"] == "Failed", "Unsafe K published")
    else:
        finite = sorted((s for s in spec if s[0] in "pnz"), key=lambda s: s[1])
        if name == "TinyMu":
            check(finite[-1][1] == 1e16 and row["status"] == "Failed" and row["missing"] == 1,
                  "Unresolved finite root was not reported")
            finite.pop()  # Explicit discrepancy, never count this case as full agreement.
        check(len(observed) == n and len(finite) == len(roots), "Full-spectrum count mismatch")
        labels = {"p": "AcceptedPositiveReal", "n": "RejectedNegative", "z": "RejectedZeroOrNearZero"}
        for (kind, expected, _, _), mode in zip(finite, roots):
            check(mode["kind"] == labels[kind], "Wrong disposition")
            value, v = mode["root"], np.array(mode["vector"])
            error = abs(value - expected) / abs(expected)
            check(error <= 0.001, "Root disagreement")
            errors.append(error)
            r = norm(k @ v - value * (g @ v)) / ((norm(k) + abs(value) * norm(g)) * norm(v))
            check(r <= 1e-8 and abs(r - mode["residual"]) <= 1e-14, "Original residual")
            residuals.append(max(r, mode["residual"]))
        positives = [m for m in roots if m["kind"] == labels["p"]]
        mac, angle = compare_modes([(v, x) for t, v, x, _ in finite if t == "p"], positives)
        selected = []
        for _, members in groupby(positives, key=lambda m: m["cluster"]):
            if len(selected) >= row["count"]:
                break
            selected.extend(m["root"] for m in members)
        check(row["selected"] == selected, "Incomplete cluster or wrong selection")
        if name == "Truncation":
            check(all(r[0] == "n" for r in sorted(spec, key=lambda s: abs(s[1]))[:2]), "Negative control")
    metrics = [max(errors, default=None), max(residuals, default=None), qr, mac, angle]
    fields = [name, KINDS[name], str(len(row["selected"])), str(row["missing"])]
    print("| " + " | ".join(fields + ["-" if x is None else f"{x:.3g}" for x in metrics]) + " |")


def negative_controls():
    # A rotated basis is equivalent. A missing, repeated or out-of-plane column is not.
    e1, e2, e3 = np.eye(3)
    reference = [(1, e1), (1, e2)]

    def modes(*vectors):
        return [{"cluster": 1, "vector": v} for v in vectors]

    compare_modes(reference, modes(e1 + e2, e1 - e2))
    for trial, reason in [(modes(e1), "Missing or extra modes"),
                          (modes(e1, e1), "Deficient modal rank"),
                          (modes(e1, e3), "Subspace angle")]:
        try:
            compare_modes(reference, trial)
        except ValueError as exc:
            check(str(exc) == reason, "Unexpected control failure")
        else:
            raise ValueError("Modal negative control escaped")


def main():
    negative_controls()
    print("SciPy", scipy.__version__, "NumPy", np.__version__, "LAPACK", ilaver())
    run = subprocess.run(["dotnet", "test", "tests/Animusphere.Cufsm.Tests", "-c", "Release",
                          "--no-build", "--filter", "FullyQualifiedName~G.ReciprocalTests.ConstructedPencil",
                          "--logger", "console;verbosity=detailed"], stdout=subprocess.PIPE, check=True)
    rows = [json.loads(line.split(b"PENCIL ", 1)[1]) for line in run.stdout.splitlines() if b"PENCIL {" in line]
    check(sorted(row["name"] for row in rows) == sorted(KINDS), "Missing/duplicate test output")
    for row in sorted(rows, key=lambda r: r["name"]):
        if "--raw" in sys.argv:
            print(json.dumps(row))
        compare(row)
    print("9 matched, 1 expected finite-root discrepancy (TinyMu), 4 K refusals.")


if __name__ == "__main__":
    main()
