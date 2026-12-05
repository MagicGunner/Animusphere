"""Read-only P1 diagnostics. Run from repo root with NumPy/SciPy; optional fresh export path."""
from pathlib import Path
import json
import hashlib
import sys

import numpy as np
from scipy.linalg import eigvals

root = Path("benchmarks/fixtures")


def read(path):
    return json.loads(path.read_bytes())


def validate(folder):
    m = read(folder / "manifest.json")
    paths = {p.relative_to(folder).as_posix() for p in folder.rglob("*") if p.is_file()}
    assert len(m["files"]) == 71
    assert paths == {"manifest.json"} | {e["path"] for e in m["files"]}
    for e in m["files"]:
        data = (folder / e["path"]).read_bytes()
        assert len(data) == e["bytes"] and hashlib.sha256(data).hexdigest() == e["sha256"]
    m.pop("generatedUtc")
    return m


manifest = validate(root)
for arg in sys.argv[1:]:
    assert manifest == validate(Path(arg))
print("71 SHA-256 entries checked. Fresh exports compared:", len(sys.argv)-1)

official = root / "official_batchcufsm5"
shapes = np.fromfile(official / "shapes.bin", "<f8").reshape(100, 10, 76)
probes = sorted(official.glob("probes/*/probe.json"))
assert len(probes) == 5
suite = root / "derived_small_suite"
cases = [(p.parent, read(p), "filteredLoadFactors") for p in probes]
for name, key in [("bc_multiterm", "loadFactors"), ("pure_bending_indefinite", "fullQzTop10Positive")]:
    cases.extend((suite, c, key) for c in read(suite / (name + ".json"))["cases"] if c["matrixFiles"])
assert len(cases) == 9
print("case | cond2(K) | QZ positive/negative/infinite | first-k relative error | MATLAB residual 2/F")
for folder, case, key in cases:
    f = case["matrixFiles"]
    K, G = [np.fromfile(folder / f[s], "<f8").reshape(f["shape"], order="F") for s in ("K", "Kg")]
    np.linalg.cholesky(K)
    alpha, beta = eigvals(K, G, homogeneous_eigvals=True)
    assert not np.any((alpha == 0) & (beta == 0))
    roots = alpha[beta != 0] / beta[beta != 0]
    assert np.isfinite(roots).all() and np.all(roots.imag == 0)
    positive = np.sort(roots.real[roots.real > 0])
    expected = np.array(case[key])
    error = max(abs(positive[:len(expected)] / expected - 1))
    assert error <= .001
    residuals = []
    if key == "filteredLoadFactors":
        assert len(expected) == 10
        vectors = shapes[case["lengthIndex1Based"]-1].T
        defect = np.linalg.norm(K @ vectors - (G @ vectors) * expected, axis=0)
        for norm in (2, "fro"):
            denom = (np.linalg.norm(K, norm) + abs(expected)*np.linalg.norm(G, norm))
            res = max(defect / (denom*np.linalg.norm(vectors, axis=0)))
            assert res <= 1e-12
            residuals.append(f"{res:.4g}")
    counts = (len(positive), int(sum(roots.real < 0)), int(sum(beta == 0)))
    assert sum(counts) == K.shape[0]
    print(folder.name if folder != suite else f["K"], f"{np.linalg.cond(K):.4g}",
          counts, f"{error:.4g}", *residuals)

# Two-point Gauss quadrature on the linear-stress midline, using C's provisional axes.
z = read(root / "derived_asymmetric_z_a01/a01_report.json")
p = z["propertiesHelpers"]
theta = p["thetaRad"]
nodes = np.array(z["node"])[:, 1:3] - [p["xcg"], p["zcg"]]
c, s = np.cos(theta), np.sin(theta)
coords = nodes @ [[c, -s], [s, c]]
for case in z["scenarios"]:
    if not case["scenarioId"].startswith("principal_M11"):
        continue
    actions = np.zeros(3)
    for _, i, j, t, _ in z["elem"]:
        ids = [int(i)-1, int(j)-1]
        xy = coords[ids]
        sigma = np.array(case["nodalStresses"])[ids]
        for u in (.5-.5/np.sqrt(3), .5+.5/np.sqrt(3)):
            w = np.array([u, 1-u])
            x1, z2 = w @ xy
            actions += (.5*t*np.linalg.norm(xy[0]-xy[1])*(w @ sigma))*np.array([1,z2,-x1])
    ref = [case["backCalculated"][k] for k in ("P","M11","M22")]
    np.testing.assert_allclose(actions, ref, rtol=1e-12, atol=1e-7)
    print(case["scenarioId"], actions)
