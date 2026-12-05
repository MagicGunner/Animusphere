"""Independent stored-pencil audit. Run with -B, pyCUFSM root and N observation directory."""
import importlib.util
import json
import sys
from decimal import Decimal, getcontext
from pathlib import Path

import numpy as np
import scipy
from scipy.io import loadmat
from scipy.linalg import eig, norm

print("NumPy", np.__version__, "SciPy", scipy.__version__)
getcontext().prec = 110
delta = 2.0**-52
k = np.array([[2., -1.], [-1., 5.]])
g = np.array([[1+delta, 1-2*delta], [1-2*delta, 1+4*delta]])
a, b = (np.vectorize(Decimal.from_float)(m) for m in (k, g))
def det(m):
    return m[0, 0]*m[1, 1]-m[0, 1]*m[1, 0]

c = det(a) + det(b) - det(a-b)
large = (c + (c*c-4*det(a)*det(b)).sqrt()) / (2*det(b))
assert large == 2**52 and det(a-b) == 0
print("110-digit quadratic large", large)
basis = np.array([[2, 1], [1, -1]])
assert np.array_equal(basis.T @ a @ basis, np.diag([9, 9]))
assert np.array_equal(basis.T @ b @ basis, np.diag([9, 9*delta]))
for name, transform in [("raw", np.eye(2, dtype=int)), ("congruent", basis)]:
    pair = [np.asarray(transform.T @ m @ transform, dtype=float) for m in (a, b)]
    ab, vectors = eig(*pair, homogeneous_eigvals=True)
    j = np.argmax(abs(ab[0]/ab[1]))
    value = (ab[0,j]/ab[1,j]).real
    v = transform @ vectors[:,j]
    residual = norm(k@v-value*(g@v))/((norm(k)+abs(value)*norm(g))*norm(v))
    error = abs(value/float(large)-1)
    print(name, ab[:,j], value, "relative", error, "residual", residual)
    if name == "congruent":
        assert error < 1e-14 and residual < 1e-14

source = Path(sys.argv[1]) / "pycufsm/solve/analysis_p.py"
spec = importlib.util.spec_from_file_location("analysis_p", source)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
work = Path(sys.argv[2])
d = json.loads((work / "export/derived_small_suite/closed_box.json").read_text())
elements = np.array(d["elem"], dtype=float)
elements[:, :3] -= 1
for name, bc, length, terms, field in [
    ("ssUniformCompressionA200mm", "S-S", 200, [1], "nodeUniform1MPa"),
    ("ccUniformCompressionL3000mmM123", "C-C", 3000, [1,2,3], "nodeUniform1MPa"),
    ("ssPureBending1kNmL3000mmM123", "S-S", 3000, [1,2,3], "nodePureBending1kNm"),
]:
    nodes = np.array(d[field], dtype=float)
    nodes[:,0] -= 1
    matrices = module.k_kg_global(nodes, elements, module.elem_prop(nodes, elements),
                                  np.array([d["prop"]]), length, bc, np.array(terms))
    observed = loadmat(work / (name + ".mat"))
    for key, matrix in zip(("K","G"), matrices):
        ref = observed[key]
        if hasattr(ref, "toarray"):
            ref = ref.toarray()
        error = norm(matrix-ref)/norm(ref)
        print(name, key, "relative Frobenius", error)
        assert error < 1e-11

coupled = json.loads((work / "export/derived_small_suite/bc_multiterm.json").read_text())
errors = []
for case in coupled["cases"]:
    for i,m in enumerate(case["m_a"]):
        for j,n in enumerate(case["m_a"]):
            row = module.bc_i1_5(case["BC"], m, n, case["physicalLength"])
            for h, value in enumerate(row, 1):
                ref = case["integrals"][f"I{h}"][i][j]
                errors.append(abs(value-ref)/max(1., abs(ref)))
print("BC integrals", len(errors), "max scaled error", max(errors))
assert len(errors) == 270 and max(errors) < 1e-12
