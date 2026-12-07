"""Independent original-pencil check. FLINT works on the exact binary64 input."""
import csv
import json
import sys
from pathlib import Path

import flint as ft
import numpy as np
from scipy.io import loadmat
from scipy.sparse.csgraph import connected_components


def read_bin(path, order="C"):
    a = np.fromfile(path, dtype="<f8")
    n = int(len(a) ** 0.5)
    return a.reshape((n, n), order=order)


def inputs(repo, work, archive):
    for row in json.loads((work / "j_inputs/j_manifest.json").read_text()):
        k, g = [read_bin(work / "j_inputs" / row[key]) for key in ("KFile", "KgFile")]
        yield "J_" + row["Name"], k, g
        if row["Name"] == "J_Box_CC_UniformComp_L3000":
            yield "J_sym_" + row["Name"], (k + k.T) / 2, (g + g.T) / 2
    for path in sorted((repo / "benchmarks/supplements/CR-v1").glob("*/K.bin")):
        yield "CR_" + path.parent.name, read_bin(path, "F"), read_bin(path.with_name("Kg.bin"), "F")
    with (repo / "docs/tasks/G3-R/g3r_9_gaps_old_vs_new.csv").open(encoding="utf-8-sig") as f:
        names = [r["name"] for r in csv.DictReader(f) if not "J_Box" in r["name"]]
    names += ["integral_ccUniformCompressionL3000mmM123", "integral_ssUniformCompressionA200mm"]
    for name in names:
        pair = loadmat(archive / "in" / (name + ".mat"))
        yield name, pair["K"], pair["G"]


def rational(a):
    return ft.fmpq_mat([[ft.fmpq(*float(x).as_integer_ratio()) for x in row] for row in a])


def basis(a, b, mu, mult, seed):
    # Apply the resolvent to a reproducible independent test space. The pole
    # dominates its columns. Rank and both original residuals are checked separately.
    n = a.nrows()
    rng = np.random.default_rng(seed)
    trial = ft.fmpq_mat(rng.integers(-100, 101, (n, mult)).tolist())
    mantissa, exponent = mu.mid().man_exp()
    mid = ft.fmpq(int(mantissa)) * ft.fmpq(2) ** int(exponent)
    shift = mid + (abs(mid) or ft.fmpq(1)) * ft.fmpq(2) ** -170
    v = (b - a * shift).solve(a * trial)
    cols = np.zeros((n, mult))
    for j in range(mult):
        scale = max(abs(v[i, j]) for i in range(n))
        cols[:, j] = [float(ft.arb(v[i, j] / scale)) for i in range(n)]
    u, sig, _ = np.linalg.svd(cols, full_matrices=False)
    if sig[-1] <= sig[0] * 1e-12:
        raise ArithmeticError("unresolved reference space")
    return u


def block_spectrum(k, g):
    a, b = [ft.arb_mat(x.tolist()) for x in (k, g)]
    n = len(k)
    # Simple real roots are certified by disjoint real projections and conjugacy.
    try:
        z, l, r = ft.acb_mat(a.solve(b)).eig(left=True, right=True)
        ordered = sorted(z, key=lambda v: v.real.mid())
        if not (all(x.imag.contains(0) and not x.real.contains(0) for x in z)
                and all(x.real < y.real for x, y in zip(ordered, ordered[1:]))):
            raise ArithmeticError("repeated or zero root")
        l = ft.acb_mat(a.transpose()).solve(l.transpose())
        for j, value in enumerate(z):
            cols = []
            for m in (l, r):
                col = [m[i, j] for i in range(n)]
                pivot = max(col, key=lambda x: float(abs(x)))
                v = [x / pivot for x in col]
                if not all(x.imag.contains(0) and x.real.rad() < ft.arb("1e-20") for x in v):
                    raise ArithmeticError("unresolved column")
                cols.append(np.array([float(x.real) for x in v])[:, None])
            yield 1 / value.real, *cols
        return
    except (ValueError, ArithmeticError, ZeroDivisionError):
        # Start over outside the generator to avoid retaining a partial result.
        raise


def exact_spectrum(k, g):
    a, b = rational(k), rational(g)
    roots = a.solve(b).charpoly().complex_roots()
    assert sum(m for z, m in roots) == len(k)
    assert sum(m for z, m in roots if z == 0) == len(k) - b.rank()
    af, bf = a, b
    for j, (z, m) in enumerate(roots):
        assert z.imag == 0
        if z != 0:
            assert z.real.rel_accuracy_bits() > 185
        yield (None if z == 0 else 1 / z.real,
               basis(af.transpose(), bf.transpose(), z.real, m, 910 + j),
               basis(af, bf, z.real, m, 520 + j))


def repeated_symmetric(k, g):
    # Positive interval Cholesky pivots prove that all eigenvalues are real.
    assert np.array_equal(k, k.T) and np.array_equal(g, g.T)
    a, b = [ft.arb_mat(x.tolist()) for x in (k, g)]
    n = len(k)
    lower = ft.arb_mat(n, n)
    for i in range(n):
        for j in range(i+1):
            value = a[i,j] - sum(lower[i,t]*lower[j,t] for t in range(j))
            if i == j:
                assert value > 0
                lower[i,j] = value.sqrt()
            else:
                lower[i,j] = value/lower[j,j]
    roots = sorted(ft.acb_mat(a.solve(b)).eig(multiple=True), key=lambda x:x.real.mid())
    assert len(roots) == n and all(z.imag.contains(0) and z.real>0 and z.real.rel_accuracy_bits()>70 for z in roots)
    groups = []
    for z in roots:
        if groups and abs(z.real-groups[-1][-1]) < abs(z.real)*ft.arb(2)**-64:
            groups[-1].append(z.real)
        else:
            groups.append([z.real])
    for j, group in enumerate(groups):
        m = len(group)
        mu = group[0].mid()
        rng = np.random.default_rng(173+j)
        trial = ft.arb_mat(rng.integers(-100,101,(n,m)).tolist())
        v = (b-a*(mu+abs(mu)*ft.arb(2)**-78)).solve(a*trial)
        cols = np.zeros((n,m))
        for col in range(m):
            scale = max(abs(v[i,col].mid()) for i in range(n))
            normalized = [v[i,col]/scale for i in range(n)]
            assert all(x.rad()<ft.arb("1e-18") for x in normalized)
            cols[:,col] = [float(x) for x in normalized]
        u, sig, _ = np.linalg.svd(cols,full_matrices=False)
        assert sig[-1]>1e-12*sig[0]
        for col, root in enumerate(group):
            yield 1/root, u[:,col:col+1], u[:,col:col+1]


def solve(k, g):
    ft.ctx.prec = 448
    n = len(k)
    groups, labels = connected_components((k != 0) | (g != 0), directed=False)
    roots, left, right, methods = [], [], [], []
    for group in range(groups):
        ix = np.flatnonzero(labels == group)
        kb, gb = [a[np.ix_(ix, ix)] for a in (k, g)]
        try:
            values = list(block_spectrum(kb, gb))
            methods.append("Arb simple")
        except (ValueError, ArithmeticError, ZeroDivisionError):
            if len(kb) > 70:
                values = list(repeated_symmetric(kb, gb))
                methods.append("Arb definite multiple")
            else:
                values = list(exact_spectrum(kb, gb))
                methods.append("rational charpoly")
        for q, l, r in values:
            for j in range(l.shape[1]):
                roots.append(q.str(115) if q is not None else "infinite")
                lv, rv = np.zeros(n), np.zeros(n)
                lv[ix], rv[ix] = l[:, j], r[:, j]
                left.append(lv)
                right.append(rv)
    assert len(roots) == n
    return dict(intervals=roots, left=np.array(left).T, right=np.array(right).T, methods=methods)


if __name__ == "__main__":
    repo, work, archive = map(Path, sys.argv[1:4])
    out = work / "reference-v2"
    out.mkdir(exist_ok=True)
    bad = []
    for name, k, g in inputs(repo, work, archive):
        if (out / (name + ".npz")).exists():
            continue
        try:
            result = solve(k, g)
            np.savez_compressed(out / (name + ".npz"), **result)
            print(name, len(k), set(result["methods"]), flush=True)
        except Exception as ex:
            bad.append((name, repr(ex)))
            print("ERROR", name, repr(ex), flush=True)
    sys.exit(bool(bad))
