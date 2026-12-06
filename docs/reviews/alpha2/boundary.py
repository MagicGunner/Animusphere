import sys
from fractions import Fraction
import numpy as np
sys.path.insert(0,'experiments/CERT')
from certifier import certify_pencil
g = 1000000000001
gap = Fraction(1000000,g)
assert gap < Fraction(1,1000000)
r = certify_pencil(np.diag([float(g-1000000),float(g)]),np.diag([float(g),float(g)]),1)
print(gap,r.status,r.published_count)
assert r.status == "Certified" and r.published_count == 2, "Truncated boundary cluster"
