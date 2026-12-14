"""Check --verify-k2-r3-integration output in an isolated folder. No engineering baselines."""
import hashlib
import json
from pathlib import Path
import struct
import sys
import zipfile

root = Path(sys.argv[1])
logs = root / "recent/log"
expected = {
    "axial": [(375, "K2.BatchTimeout")],
    "fixedCompression": [(40, "K2.Failed")],
    "mixedLength": [(40, "InitialUnstable")],
    "nearCritical": [(40, "InitialIndeterminate")],
    "allTension": [(40, "NoPositiveRoot"), (375, "NoPositiveRoot")],
    "member": [(600, "InitialUnstable")],
}
assert not list(logs.glob("*.tmp"))
count = 0
seen = set()
for path in sorted(logs.glob("*.zip")):
    with zipfile.ZipFile(path) as archive:
        assert archive.testzip() is None
        meta = json.loads(archive.read("run.json"))
        inp = json.loads(archive.read("input.json"))
        assert meta["InputHash"] == inp["InputHash"] and meta["MeshHash"] == inp["Mesh"]["ContentHash"]
        case = inp["CaseId"]
        if case == "axial" and meta["DeadlineMs"] == 1:
            assert meta["Diagnostics"][0]["Code"] == "K2.BatchTimeout" and "early" not in seen
            seen.add("early")
            continue
        assert case not in seen
        seen.add(case)
        pairs = [(s["LengthMm"], s["Outcome"]) for s in meta["Points"]]
        assert pairs == expected[case], (case, pairs)
        assert (inp["MemberAnalysis"] is not None) == (case == "member")
        if case == "axial":
            assert meta["CompletedLengthsMm"] == [40]
        for entry in meta["Points"]:
            folder = entry["Folder"]
            point = json.loads(archive.read(folder + "point.json"))
            n = point["Order"]
            assert len(point["ReducedDofsZeroBased"]) == n
            diagnostics = point["Diagnostics"]
            if case == "axial":
                # The in-flight timer interrupts the second point. Compare to the matching completed scan.
                passed = json.loads((root / "axial.json").read_bytes())
                assert passed["Manifest"]["InputHash"] == meta["InputHash"]
                diagnostics = passed["points"][1]["Diagnostics"]
            identities = " ".join(d["Reason"] for d in diagnostics)
            matrices = {}
            for key in point["Matrices"]:
                data = archive.read(folder + key + ".csv").decode("utf-8")
                rows = [list(map(float, row.split(","))) for row in data.splitlines()]
                assert len(rows) == n and all(len(row) == n for row in rows)
                binary = b"".join(struct.pack("<d", v) for col in zip(*rows) for v in col)
                assert hashlib.sha256(binary).hexdigest() in identities, (case, key)
                matrices[key] = rows
                count += 1
            assert {"K", "Kg"} <= matrices.keys()
            assert ("KgFixed" in matrices) == (inp.get("FixedAxialForceN") is not None)
            assert ("Keff" in matrices) == (case == "fixedCompression")
            if "Keff" in matrices:
                assert all(matrices["K"][i][j] - matrices["KgFixed"][i][j] == matrices["Keff"][i][j]
                           for i in range(n) for j in range(n))
            print(case, entry["LengthMm"], n, entry["Outcome"], *matrices)
assert seen == set(expected) | {"early"}
print(len(seen), "archives,", count, "matrix hashes matched")
