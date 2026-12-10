"""Cross-check the candidate at the original matrix and raw result boundary."""
import csv
import hashlib
import io
import json
import math
import struct
import sys
from fractions import Fraction
from pathlib import Path

import flint as ft
import numpy as np
from scipy.io import loadmat

from reference import read_bin, rational


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def digest(a, order):
    return hashlib.sha256(a.astype("<f8", copy=False).tobytes(order=order)).hexdigest()


def vectors(path, n):
    with io.BytesIO(path.read_bytes()) as f:
        data = []
        for i in range(6):
            count, = struct.unpack("<i", f.read(4))
            arr = np.frombuffer(f.read(count * 8), dtype="<f8")
            data.append(arr if i % 3 == 0 else arr.reshape((n, -1), order="F"))
        assert not f.read(1)
    return data


def residual(k, g, q, v):
    # Scale the two terms separately to handle subnormal relative input scales.
    ek, eg = [math.frexp(float(np.max(abs(x))))[1] for x in (k, g)]
    a, b = np.ldexp(k, -ek), np.ldexp(g, -eg)
    alpha, beta = [], []
    for x in q:
        if math.isinf(x):
            alpha.append(1.)
            beta.append(0.)
        else:
            mant, exp = math.frexp(x)
            e = exp + eg - ek
            alpha.append(math.ldexp(mant, min(0, e)))
            beta.append(math.ldexp(1., -max(0, e)))
    alpha, beta = np.array(alpha), np.array(beta)
    den = (abs(beta) * np.linalg.norm(a) + abs(alpha) * np.linalg.norm(b)) * np.linalg.norm(v, axis=0)
    num = np.linalg.norm((a @ v) * beta - (b @ v) * alpha, axis=0)
    assert np.all(np.isfinite(v)) and np.all(np.linalg.norm(v, axis=0) > 0)
    assert np.all((den > 0) | ((num == 0) & np.isinf(q) & (not g.any())))
    valid = den > 0
    return float(np.max(num[valid] / den[valid])) if valid.any() else None


def groups(q):
    pieces = []
    for j, x in enumerate(q):
        same = j and (x == q[j-1] or (np.isfinite(x) and np.isfinite(q[j-1])
                    and x * np.sign(q[j-1]) > 0 and abs(x-q[j-1]) <= max(abs(x), abs(q[j-1])) * 1e-6))
        if not same:
            pieces.append([])
        pieces[-1].append(j)
    return pieces


def space(ref, got, blocks):
    min_mac, max_angle, min_ratio = 1., 0., 1.
    for ix in blocks:
        cols = [x[:, ix] / np.linalg.norm(x[:, ix], axis=0) for x in (ref, got)]
        if len(ix) == 1:
            min_mac = min(min_mac, abs(np.vdot(cols[0], cols[1])) ** 2)
            continue
        u, su, _ = np.linalg.svd(cols[0], full_matrices=False)
        v, sv, _ = np.linalg.svd(cols[1], full_matrices=False)
        min_ratio = min(min_ratio, sv[-1]/sv[0], su[-1]/su[0])
        max_angle = max(max_angle, np.arcsin(min(1., np.linalg.norm(v - u @ (u.T @ v), 2))))
    return [float(min_mac), float(max_angle), float(min_ratio)]


def finite_error(q, candidate):
    assert np.array_equal(np.isposinf(q), np.isposinf(candidate))
    finite = np.isfinite(q)
    return float(np.max(abs(candidate[finite]/q[finite]-1), initial=0))


def exact_guards(k, g):
    a, b = rational(k), rational(g)
    if a.rank() < len(k) and rational(np.vstack((k, g))).rank() < len(k):
        return "SingularPencil"
    for i in range(1, len(k)+1):
        if rational(k[:i, :i]).det() <= 0:
            return "NonPositiveK"
    threshold = max(sum(abs(a[i, j]) for j in range(len(k))) for i in range(len(k))) / 10**12
    for i in range(len(k)):
        a[i,i] -= threshold
    assert a.det() <= 0 and len(k) == 2
    return "SmallPivot"


def compare_bounds(k, g, truth, comps):
    # Match multiplicities by consuming the containing interval with earliest upper endpoint.
    # This accommodates identical eigenvalues across independent blocks.
    ranges = []
    clipped = 0
    for c in comps:
        if c["Kind"] == "inf":
            continue
        a, b = [ft.arb(float(c[x])) for x in ("LambdaLo", "LambdaHi")]
        assert a <= b
        for j, key in enumerate(("ExactLambdaLoRational", "ExactLambdaHiRational")):
            st = c[key]
            if "..." in st:
                clipped += 1
            else:
                bound = Fraction(st)
                d = Fraction.from_float(float(c["LambdaHi" if j else "LambdaLo"]))
                assert (d >= bound if j else d <= bound)
        ranges.extend([(a,b)] * c["Multiplicity"])
    exact = []
    if np.array_equal(k, np.diag(np.diag(k))) and np.array_equal(g, np.diag(np.diag(g))):
        exact = sorted(Fraction.from_float(x)/Fraction.from_float(y) for x,y in zip(k.diagonal(),g.diagonal()) if y)
    def dyadic(v):
        m, e = v.man_exp()
        return Fraction(int(m)) * Fraction(2)**int(e)
    polynomial = None
    def endpoint_proven(point):
        nonlocal polynomial
        if not point or not point.is_exact():
            return False
        shared=sum(z is not None and z.contains(point) for z in truth)
        if not shared:
            return False
        if polynomial is None:
            from scipy.sparse.csgraph import connected_components
            nb,labels=connected_components((k!=0)|(g!=0),directed=False)
            polynomial=[]
            for block in range(nb):
                ix=np.flatnonzero(labels==block)
                a,b=[rational(x[np.ix_(ix,ix)]) for x in (k,g)]
                polynomial.append(a.solve(b).charpoly())
        exact_q=dyadic(point)
        mu=ft.fmpq(exact_q.denominator,exact_q.numerator)
        multiplicity=0
        for poly in polynomial:
            while poly.degree()>0 and poly(mu)==0:
                multiplicity+=1
                poly=poly.derivative()
        return multiplicity==shared
    misses, uncertain = 0, 0
    for j, z in enumerate(sorted((x for x in truth if x is not None), key=lambda x: x.mid())):
        fit = [i for i,(a,b) in enumerate(ranges) if (a <= z and z <= b)]
        if not fit and exact:
            fit = [i for i,(a,b) in enumerate(ranges) if dyadic(a) <= exact[j] <= dyadic(b)]
        if not fit:
            fit = [i for i,(a,b) in enumerate(ranges) if not (b < z or z < a)]
            if fit:
                proved = [i for i in fit if any(z.contains(point) and endpoint_proven(point) for point in ranges[i])]
                if proved: fit = proved
                else: uncertain += 1
            else:
                misses += 1
                continue
        ranges.pop(min(fit, key=lambda i: ranges[i][1].mid()))
    return misses, uncertain, clipped


def oracle(name, work, archive):
    fresh = work / "reference-v2" / (name + ".npz")
    if fresh.exists():
        with np.load(fresh) as f:
            truth = [None if x == "infinite" else ft.arb(str(x)) for x in f["intervals"]]
            return truth, f["left"], f["right"], "N2:" + ",".join(sorted(set(f["methods"])))
    with np.load(archive / "cert" / (name + ".npz")) as f:
        truth = []
        for c in json.loads(str(f["intervals"])):
            truth.extend([None if c["lam"] == "infinite" else ft.arb(c["lam"])] * c["multiplicity"])
        q = np.array([np.inf if x is None else float(x) for x in truth])
        assert np.allclose(q, f["q"], rtol=1e-14, atol=0)
        path=work/"independent-g2-roots"/(name+".json")
        independent=[None if z=="infinite" else ft.arb(z) for z in read_json(path)]
        sequence=lambda a: np.argsort([np.inf if x is None else float(x) for x in a],kind="stable")
        new_order,old_order=sequence(independent),sequence(truth)
        values=np.array([np.inf if x is None else float(x) for x in independent])
        assert np.allclose(values[new_order],q[old_order],rtol=1e-13,atol=0)
        return ([independent[j] for j in new_order], f["left"][:,old_order], f["right"][:,old_order],
                "N2:independent roots; G2:"+str(f["method"])+" columns")


def audit(name, k, g, request, src_hashes, dev, work, archive):
    n = len(k)
    primary = read_json(dev)
    obs = read_json(work / "capture" / (name+".json"))
    c, orig = obs["Certification"], primary["Certification"]
    p = obs["Provenance"]
    digests = [digest(x,"C") for x in (k,g)]
    assert digests == src_hashes
    for run in (obs, primary):
        assert [run["Provenance"][key] for key in ("KSha256RowMajor","KgSha256RowMajor")] == digests
        assert [run["Provenance"][key] for key in ("KSha256ColMajor","KgSha256ColMajor")] == [digest(x,"F") for x in (k,g)]
        assert run["Certification"]["RequestedCount"] == request and not run["Permissions"]["CanPublishEngineeringResults"]
    for key in ("Status","PositiveCount","NegativeCount","InfiniteCount","FloorCount","PublishedCount"):
        assert c[key] == orig[key], key
    full, right, left, pub, pr, pl = vectors(work / "capture" / (name+".bin"), n)
    assert np.array_equal(pub, np.array(orig["PublishedLambdas"] or []))
    assert np.array_equal(pr.ravel(order="F"), np.array(orig["PublishedVectorsColMajor"] or []))
    counts = [c[x] for x in ("PositiveCount","NegativeCount","InfiniteCount","FloorCount")]
    res = dict(name=name,n=n,k=request,shaK=digests[0],shaG=digests[1],status=c["Status"],reason=c["ReasonCode"],
               counts=counts,pub=len(pub),ms=orig["TotalElapsedMilliseconds"],workerJob=orig["WorkerPeakJobCommitBytes"],
               workerWS=orig["WorkerPeakWorkingSetBytes"],issues=[])
    def check(ok, message):
        if not ok:
            res["issues"].append(message)
    if c["Status"] == 3:
        assert not len(full) and not len(pub) and c["UndecidableCount"] == n
        assert exact_guards(k,g) in c["ReasonCode"]
        res["oracle"]="N2:exact guard"
        return res
    truth, rl, rr, res["oracle"] = oracle(name, work, archive)
    q = np.array([np.inf if x is None else float(x) for x in truth])
    assert len(q) == n and np.array_equal(np.array(orig["FullLambdas"],dtype=float), full)
    # Clients require only positive roots strictly above the decimal floor.
    inf, neg, floor = int(np.isinf(q).sum()), int((q<0).sum()), int(((q>0)&(q<=1e-12)).sum())
    pos = n-inf-neg-floor
    assert counts == [pos,neg,inf,floor] and c["UndecidableCount"] == c["ComplexCount"] == 0
    si, ci = np.argsort(q), np.argsort(full)
    order = si[(q[si] > 1e-12) & np.isfinite(q[si])]
    clusters = groups(q[order])
    end = 0
    if pos >= request:
        for group in clusters:
            end += len(group)
            if end >= request:
                break
    assert (c["Status"],len(pub)) == ((1,end) if pos>=request else (2,0))
    if pos:
        res["minPositive"]=float(q[order[0]])
    checks = [residual(k,g,full,right), residual(k.T,g.T,full,left)]
    refchecks = [residual(k,g,q,rr),residual(k.T,g.T,q,rl)]
    res["fullResRL"], res["referenceResRL"] = checks, refchecks
    res["relativeFull"] = finite_error(q[si],full[ci])
    check(res["relativeFull"] <= 1e-3, "full root error")
    check(all(x is None or x<=1e-8 for x in checks), "full original residual")
    check(all(x is None or x<=1e-8 for x in refchecks), "reference residual")
    res["basisRankRL"] = [int(np.sum(x > 1e-12*x[0])) for x in (np.linalg.svd(v / np.linalg.norm(v,axis=0),compute_uv=False) for v in (right,left))]
    check(min(res["basisRankRL"]) == n, "full basis rank")
    for key, ref, candidate in (("fullR",rr,right),("fullL",rl,left)):
        score=space(ref[:,si],candidate[:,ci],groups(q[si]))
        res[key]=score
        check(score[0]>=.999 and score[1]<=1e-6 and score[2]>1e-12,key+" space")
    res["missUncertainClipped"] = list(compare_bounds(k,g,truth,c["Components"]))
    check(res["missUncertainClipped"][0] == 0,"finite interval miss")
    check(res["missUncertainClipped"][1] == 0,"finite interval unresolved")
    if end:
        ix=order[:end]
        expected=groups(q[ix])
        assert c["PublishedCount"]==end
        check([len(x) for x in expected] == [v["Multiplicity"] for v in c["PublishedClusters"]],"prefix cluster partition")
        res["relativePrefix"] = finite_error(q[ix],pub)
        res["prefixResRL"] = [residual(k,g,pub,pr),residual(k.T,g.T,pub,pl)]
        check(res["relativePrefix"]<=1e-3 and max(res["prefixResRL"])<=1e-8, "prefix values or residual")
        for key, ref, candidate in (("prefixR",rr,pr),("prefixL",rl,pl)):
            score=space(ref[:,ix],candidate,expected)
            res[key]=score
            check(score[0]>=.999 and score[1]<=1e-6 and score[2]>1e-12,key+" space")
    check(res["ms"]<=120000 and max(res["workerJob"],res["workerWS"])<=512*1024**2,"observed time or worker peak")
    return res


def run(repo,work,archive,dest):
    ft.ctx.prec=512
    jobs=[]
    dev=work/"run/developer/full_run"
    with (repo/"docs/tasks/G2/inventory.csv").open(encoding="utf-8-sig") as f:
        for row in csv.DictReader(f):
            name=row["name"]
            d=loadmat(archive/"in"/(name+".mat"))
            jobs.append((name,d["K"],d["G"],int(d["count"].item()),[row["K"],row["G"]],dev/"g2_envelopes"/(name+".json")))
    for row in read_json(work/"j_inputs/j_manifest.json"):
        name="J_"+row["Name"]
        k,g=[read_bin(work/"j_inputs"/row[key]) for key in ("KFile","KgFile")]
        jobs.append((name,k,g,row["Request"],[row["KSha256RowMajor"],row["KgSha256RowMajor"]],dev/("envelope_"+name+".json")))
        if row["Name"]=="J_Box_CC_UniformComp_L3000":
            name="J_sym_"+row["Name"]
            k,g=(k+k.T)/2,(g+g.T)/2
            jobs.append((name,k,g,row["Request"],[digest(x,"C") for x in (k,g)],dev/("envelope_"+name+".json")))
    for path in sorted((repo/"benchmarks/supplements/CR-v1").glob("*/K.bin")):
        k,g=read_bin(path,"F"),read_bin(path.with_name("Kg.bin"),"F")
        name="CR_"+path.parent.name
        jobs.append((name,k,g,6,[digest(x,"C") for x in (k,g)],dev/("envelope_"+name+".json")))
    assert len(jobs)==len(set(x[0] for x in jobs))==192
    rows=[]
    for job in jobs:
        try:
            rows.append(audit(*job,work,archive))
        except Exception as ex:
            import traceback
            traceback.print_exc()
            rows.append(dict(name=job[0],issues=["comparison incomplete: "+repr(ex)]))
    for row in rows:
        row["independentStatus"]="Failed" if row["issues"] else "Passed"
    dest.write_text(json.dumps(rows,indent=1,allow_nan=False)+"\n",encoding="utf-8",newline="\n")
    print(len(rows),"pairs;",sum(bool(r["issues"]) for r in rows),"with issues")
    return int(any(r["issues"] for r in rows))


if __name__=="__main__":
    sys.exit(run(*map(Path,sys.argv[1:])))
