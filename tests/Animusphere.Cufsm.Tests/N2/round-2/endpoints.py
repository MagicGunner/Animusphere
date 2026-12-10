"""Independently consume exact rational intervals with multiplicity on original pencils."""
import hashlib
import json
import sys
from collections import Counter
from fractions import Fraction
from pathlib import Path

import flint as ft
import numpy as np
from scipy.io import loadmat
from scipy.sparse.csgraph import connected_components

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from compare import oracle, read_json, read_bin, rational


def dyadic(point):
    m, e = point.man_exp()
    return Fraction(int(m)) * Fraction(2)**int(e)


def matrices(repo, work, archive, name):
    if name.startswith("CR_"):
        base = repo / "benchmarks/supplements/CR-v1" / name[3:]
        return [read_bin(base / (s + ".bin"), "F") for s in ("K", "Kg")]
    if name.startswith("J_"):
        sym = name.startswith("J_sym_")
        prefix = name[6:] if sym else name[2:]
        matrices = [read_bin(work / "j_inputs" / (prefix + "_" + s + ".bin")) for s in ("K", "Kg")]
        return [(a + a.T)/2 for a in matrices] if sym else matrices
    data = loadmat(archive / "in" / (name + ".mat"))
    return data["K"], data["G"]


def main(repo, work, archive):
    root = work / "run/developer/full_run"
    files = list((root/"g2_envelopes").glob("*.json")) + list(root.glob("envelope_*.json"))
    assert len(files) == 192
    ft.ctx.prec = 768
    counts = Counter()
    failures = []
    digest = hashlib.sha256()
    per_case = {}
    for path in sorted(files):
        name = path.stem.removeprefix("envelope_")
        cert = read_json(path)["Certification"]
        if cert["Status"] == 3:
            assert not cert["Components"]
            continue
        truth, _, _, _ = oracle(name, work, archive)
        refined = work/"refined-endpoints"/(name+".json")
        if refined.exists():
            truth = [None if s=="infinite" else ft.arb(s) for s in read_json(refined)]
        roots = sorted((dyadic(z.lower()), dyadic(z.upper())) for z in truth if z is not None)
        ranges = []
        ends = 0
        for c in cert["Components"]:
            if c["Kind"] == "inf":
                continue
            pair = []
            for key in ("Lo","Hi"):
                s = c["ExactLambda" + key + "Rational"]
                q = Fraction(s)
                assert str(q) == s and q.denominator > 0
                out = Fraction.from_float(c["Lambda" + key])
                assert out <= q if key == "Lo" else q <= out
                digest.update((name+"\t"+key+"\t"+str(q.numerator)+"\t"+str(q.denominator)+"\n").encode("ascii"))
                counts["longerThan80"] += len(s)>80
                counts["maxChars"] = max(counts["maxChars"], len(s))
                ends += 1
                pair.append(q)
            assert pair[0] <= pair[1]
            ranges.extend([tuple(pair)]*c["Multiplicity"])
        assert len(roots)==len(ranges)
        counts["endpoints"] += ends
        counts["finiteRoots"] += len(roots)
        ranges.sort(key=lambda v:v[1])
        polys = None
        verified = {}
        def is_root(q, lo, hi):
            nonlocal polys
            if q == 0:
                return False
            if q not in verified:
                if polys is None:
                    k,g = matrices(repo,work,archive,name)
                    nb, labels = connected_components((k!=0)|(g!=0),directed=False)
                    polys=[]
                    for block in range(nb):
                        ix=np.flatnonzero(labels==block)
                        a,b=[rational(x[np.ix_(ix,ix)]) for x in (k,g)]
                        polys.append(a.solve(b).charpoly())
                reciprocal = ft.fmpq(q.denominator,q.numerator)
                multiplicity=0
                for p in polys:
                    while p.degree()>0 and p(reciprocal)==0:
                        multiplicity+=1
                        p=p.derivative()
                verified[q]=multiplicity==sum(x<=q<=y for x,y in roots)
            return lo<=q<=hi and verified[q]
        for index,(lo,hi) in enumerate(roots):
            fit=next((i for i,(a,b) in enumerate(ranges) if a<=lo and hi<=b),None)
            if fit is None:
                fit=next((i for i,(a,b) in enumerate(ranges) if a<=hi and lo<=b
                          and (is_root(a,lo,hi) or is_root(b,lo,hi))),None)
                if fit is not None:
                    counts["exactBoundaryResolved"]+=1
            if fit is None:
                failures.append([name,index+1])
            else:
                ranges.pop(fit)
        per_case[name]=[ends,len(roots),len(ranges)]
    assert counts["endpoints"] == 44164
    result=dict(counts=counts,canonicalStreamSha256=digest.hexdigest(),unmatched=failures,byCase=per_case)
    (work/"endpoints.json").write_text(json.dumps(result,indent=1)+"\n")
    print(dict(counts), "unmatched",len(failures))
    return int(bool(failures))


if __name__=="__main__":
    sys.exit(main(*map(Path,sys.argv[1:])))
