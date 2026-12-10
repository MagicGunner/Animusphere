"""Refine the two closest frozen-CUFSM reference roots in 60-digit decimal arithmetic."""
import json
import sys
from decimal import Decimal as D, getcontext
from pathlib import Path

getcontext().prec = 60


def vector(values):
    return [D.from_float(float(x)) for x in values]


def dot(x, y):
    return sum(a*b for a, b in zip(x, y))


def mul(matrix, x):
    return [dot(row, x) for row in matrix]


def factor(matrix):
    # Partial pivoting. Reuse the shifted factorization for fixed-shift inverse iteration.
    n = len(matrix)
    perm = list(range(n))
    for k in range(n):
        pivot = max(range(k, n), key=lambda i: abs(matrix[i][k]))
        matrix[k], matrix[pivot] = matrix[pivot], matrix[k]
        perm[k], perm[pivot] = perm[pivot], perm[k]
        for i in range(k + 1, n):
            t = matrix[i][k] / matrix[k][k]
            matrix[i][k] = t
            for j in range(k + 1, n):
                matrix[i][j] -= t * matrix[k][j]
    return matrix, perm


def solve(lu, perm, rhs):
    x = [rhs[i] for i in perm]
    for i, row in enumerate(lu):
        x[i] -= dot(row[:i], x[:i])
    for i in reversed(range(len(x))):
        x[i] = (x[i] - dot(lu[i][i+1:], x[i+1:])) / lu[i][i]
    return x


def mac(x, y):
    return dot(x, y)**2 / (dot(x, x)*dot(y, y))


def refine(elastic, geometric, shift, seed):
    lu, perm = factor([[k-shift*g for k, g in zip(kr, gr)] for kr, gr in zip(elastic, geometric)])
    u = seed
    for _ in range(12):
        y = solve(lu, perm, mul(geometric, u))
        scale = dot(y, y).sqrt()
        u = [z/scale for z in y]
    ku, gu = mul(elastic, u), mul(geometric, u)
    root = dot(u, ku)/dot(u, gu)
    residual = sum((a-root*b)**2 for a, b in zip(ku, gu)).sqrt()
    norm = lambda m: sum(dot(row, row) for row in m).sqrt()
    return root, u, residual/(norm(elastic)+abs(root)*norm(geometric))


def main(folder):
    data = json.loads((folder/'near-reference.json').read_text())
    k, g = ([vector(row) for row in data[key]] for key in ('K', 'G'))
    rows = []
    for i, shift in enumerate(vector(data['lambda'])):
        seed = vector(data['right'][i])
        lam, v, rr = refine(k, g, shift, seed)
        ll, w, lr = refine(list(zip(*k)), list(zip(*g)), shift, vector(data['left'][i]))
        assert max(rr, lr) < D('1e-30') and abs(ll/lam-1) < D('1e-28')
        rows.append(dict(mode=i+1, root=str(lam), right=[str(z) for z in v], left=[str(z) for z in w],
                         rightResidual=str(rr), leftResidual=str(lr), qzMac=float(mac(v, seed)),
                         applicationMac=float(mac(v, vector(data['observed'][i])))))
    assert D(rows[0]['root']) < D(rows[1]['root'])
    (folder/'near-decimal.json').write_text(json.dumps(dict(a=data['a'], digits=60, modes=rows),indent=2))


if __name__ == '__main__':
    main(Path(sys.argv[1]))
