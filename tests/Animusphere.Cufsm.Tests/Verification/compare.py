"""Independent N1 checks. Real finite roots and true infinity, aligned free DOFs."""
import math
import numpy as np
from scipy import linalg

ROOT, FLOOR, GAP, RESIDUAL, MAC, ANGLE = .001, 1e-12, 1e-6, 1e-8, .999, 1e-6


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def metadata(reference, actual):
    require(reference == actual, f"metadata mismatch {reference!r} vs {actual!r}")


def real(x):
    require(not np.iscomplexobj(x), "complex input")
    a = np.asarray(x, dtype=float)
    require(a.size and np.isfinite(a).all(), "empty or nonfinite data")
    return a


def errors(reference, actual, *, atol, rtol=1e-9):
    """Max entry error and relative Euclidean/Frobenius error in common units.
    Require both entrywise and norm bounds. atol has the units of the block.
    """
    a, b = real(reference), real(actual)
    require(a.shape == b.shape, "shape mismatch")
    require(min(real([atol, rtol])) >= 0, "negative tolerance")
    with np.errstate(over="raise", invalid="raise"):
        d = abs(b - a)
        worst = np.unravel_index(np.argmax(d), d.shape)
        peak = float(d[worst])
        scale = max(float(abs(a).max()), peak, atol) or 1.
        nr, nd = np.linalg.norm(a / scale), np.linalg.norm(d / scale)
        rel = nd / nr if nr else (math.inf if nd else 0.)
        require(np.all(d <= atol + rtol * abs(a)) and
                nd <= atol / scale + rtol * nr,
                f"entry/norm error, peak={peak} at {worst}, relative={rel}")
        return peak, rel


def quotient(alpha, beta):
    require(np.isfinite([alpha, beta]).all(), "nonfinite homogeneous pair")
    require(alpha.imag == beta.imag == 0, "complex spectrum")
    if beta == 0:
        require(alpha != 0, "indeterminate 0/0")
        return math.inf
    x = float(alpha.real) / float(beta.real)
    require(math.isfinite(x) and (x != 0 or alpha == 0), "unrepresentable finite root")
    return x


def kind(x):
    if x == math.inf:
        return "infinite"
    require(math.isfinite(x), "invalid root")
    return "positive" if x > FLOOR else "small" if x > 0 else "negative" if x < 0 else "zero"


def qz(k, g):
    w, v = linalg.eig(real(k), real(g), homogeneous_eigvals=True)
    r = np.array([quotient(*pair) for pair in w.T])
    order = np.argsort(r, kind="stable")
    return r[order], real(v[:, order])


def unit(v):
    v = real(v)
    scale = abs(v).max(axis=0)
    require(np.all(scale > 0), "zero vector")
    x = v / scale
    return x / np.linalg.norm(x, axis=0)


def residual(k, g, x, v):
    """Original matrices, vector 2-norm and matrix Frobenius norms.
    Scale the two weighted terms together without forming x * max(G).
    """
    k, g, v = real(k), real(g), unit(v)
    require(v.ndim == 1 and k.shape == g.shape == (v.size, v.size), "residual shape")
    factors = (0., 1.) if kind(x) == "infinite" else (1., x)
    terms = []
    for matrix, factor in zip((k, g), factors):
        peak = float(abs(matrix).max())
        if factor and peak:
            m, e = math.frexp(factor)
            p, j = math.frexp(peak)
            terms.append((matrix / peak, m * p, e + j))
        else:
            terms.append((matrix, 0., -5000))
    exponent = max(t[2] for t in terms)
    require(exponent > -5000, "undefined zero residual denominator")
    a, b = [t * math.ldexp(m, e - exponent) for t, m, e in terms]
    return float(np.linalg.norm(a @ v - b @ v) /
                 (np.linalg.norm(a) + np.linalg.norm(b)))


def clusters(roots):
    start = 0
    for i in range(1, len(roots)):
        a, b = roots[i-1:i+1]
        if kind(a) != kind(b) or (a != b and abs(a-b) > GAP * max(abs(a), abs(b))):
            yield slice(start, i)
            start = i
    if len(roots):
        yield slice(start, len(roots))


def prefix(positive, k):
    require(k >= 1 and all(kind(x) == "positive" for x in positive), "invalid prefix")
    return next((s.stop for s in clusters(positive) if s.stop >= k), len(positive))


def match(reference, actual):
    """Monotone one-to-one matching. No sorting of a published sequence."""
    a, b = list(reference), list(actual)
    for seq in (a, b):
        for x in seq:
            kind(x)
        require(seq == sorted(seq), "unsorted spectrum")
    i = j = 0
    missing, extra, rel = [], [], []
    while i < len(a) and j < len(b):
        x, y = a[i], b[j]
        error = 0. if x == y else abs(y-x)/abs(x) if x and math.isfinite(x) else math.inf
        if kind(x) == kind(y) and error <= ROOT:
            rel.append(error)
            i += 1
            j += 1
        elif x < y:
            missing.append((i, x))
            i += 1
        else:
            extra.append((j, y))
            j += 1
    missing.extend(enumerate(a[i:], i))
    extra.extend(enumerate(b[j:], j))
    require(not missing and not extra, f"missing={missing}, extra={extra}")
    return np.array(rel)


def modes(roots, reference, actual, weights):
    """Weights multiply aligned DOFs (e.g. inverse reference length)."""
    a, b, w = real(reference), real(actual), real(weights)
    require(w.ndim == 1 and min(w) > 0 and a.shape == b.shape == (w.size, len(roots)),
            "mode dimensions or weights")
    a, b = [unit(unit(v) * w[:, None]) for v in (a, b)]
    loss = angle = 0.
    for s in clusters(roots):
        if s.stop == s.start + 1:
            mac = float(a[:, s.start] @ b[:, s.start]) ** 2
            require(mac >= MAC, f"wrong pairing at {s.start}, MAC={mac}")
            loss = max(loss, 1 - mac)
        else:
            u, v = [linalg.orth(x[:, s]) for x in (a, b)]
            require(u.shape[1] == v.shape[1] == s.stop-s.start, f"rank loss {s}")
            theta = float(max(linalg.subspace_angles(u, v)))
            require(theta <= ANGLE, f"cluster {s}, principal angle={theta}")
            angle = max(angle, theta)
    return loss, angle


def check_pairs(k, g, roots, vectors, limit=RESIDUAL):
    require(real(vectors).shape == (len(k), len(roots)), "pair dimensions")
    r = np.array([residual(k, g, x, v) for x, v in zip(roots, vectors.T)])
    require(np.all(r <= limit), f"residual[{r.argmax()}]={max(r)} > {limit}")
    return r
