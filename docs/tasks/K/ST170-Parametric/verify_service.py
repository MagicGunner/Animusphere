"""Verify signed critical loads, guard outcomes and state retention on the service path."""
import json
import math
import sys
from pathlib import Path

folder = Path(sys.argv[1])
def read(name):
    return json.loads((folder / (name + ".json")).read_text(encoding="utf-8"))

for name in ("bend", "axial", "fixedZero", "fixedPlus", "fixedMinus", "propPlus", "propMinus", "propScaled"):
    run = read(name)
    assert run["status"] == "Completed" and run["wallMs"] <= 180000, name
    assert all(p["status"] == "CertifiedModes" and p["modes"] for p in run["points"]), name
for name, reference, factor in (("fixedZero", "bend", 1), ("propScaled", "propPlus", 3)):
    for p, q in zip(read(name)["points"], read(reference)["points"], strict=True):
        assert p["LengthMm"] == q["LengthMm"]
        for m, n in zip(p["modes"], q["modes"], strict=True):
            assert math.isclose(m["LoadFactorLambda"] * factor, n["LoadFactorLambda"], rel_tol=1e-6)
            for key in ("CriticalAxialForceN", "CriticalMomentXMxNmm"):
                assert math.isclose(m[key], n[key], rel_tol=1e-6, abs_tol=1e-8)
for name, expected in (("below", "CertifiedModes"), ("near", "InitialIndeterminate"), ("above", "InitialUnstable")):
    p = read(name)["points"][0]
    assert p["LengthMm"] == 40 and p["status"] == expected
    assert bool(p["modes"]) == (name == "below")
assert all(p["status"] == "NoPositiveRoot" and not p["modes"] for p in read("allTension")["points"])
assert len(read("refusals")) == 11
print("Twelve complete sweeps, signed states, scaling, pure-load limit and eleven guard cases verified.")
