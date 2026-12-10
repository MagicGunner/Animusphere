"""Verify the signed checkout, original paper trail, recovered references and offline environment."""
import csv
import hashlib
import json
import platform
import subprocess
import sys
from pathlib import Path

def sha(p):
    return hashlib.sha256(p.read_bytes()).hexdigest()

def read(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))

def entries(base,rows,key):
    for row in rows:
        p=base/row[key]
        assert p.stat().st_size==int(row["bytes"]) and sha(p)==row["sha256"].lower(),p
    return len(rows)

def main(repo,work,g2,old,fix,snapshot,wheels):
    result={}
    developer=Path("D:/00-Code/Animusphere-Evidence/G3-R-n2fix")
    assert sha(snapshot)=="07cd2e35573d8f524c12ec39dcb995123d89947f540dee104fbe4646d18be238"
    rows=read(snapshot)["files"]
    assert len(rows)==sum(x.is_file() for x in developer.rglob("*"))==214
    result["developerArchive"]=[sha(snapshot),entries(developer,rows,"path")]
    rows=read(repo/"docs/tasks/G3-R/files_sha256.json")["files"]
    result["fixCheckoutCount"]=entries(fix,rows,"path")
    assert len(rows)==21
    render=[]
    for row in rows:
        p=row["path"]
        blob=subprocess.check_output(["git","-C",str(repo),"cat-file","blob","HEAD:"+p])
        assert blob==(fix/p).read_bytes().replace(b"\r\n",b"\n")== (repo/p).read_bytes().replace(b"\r\n",b"\n")
        render.append(dict(path=p,developer=row["sha256"],signedCheckout=sha(repo/p),
                           gitBlobSha256=hashlib.sha256(blob).hexdigest()))
    result["fixIdentity"]=render
    for root in (repo/"benchmarks/fixtures",repo/"benchmarks/supplements/CR-v1"):
        manifest=root/"manifest.json"
        rows=read(manifest)["files"]
        assert {x.relative_to(root).as_posix() for x in root.rglob("*") if x.is_file()}=={r["path"] for r in rows}|{"manifest.json"}
        result[root.name]=[entries(root,rows,"path"),sha(manifest)]
    allfiles=old/"all-files.csv"
    assert sha(allfiles)=="b8bcbb1fa7ff2ba48fd26e3227a9fcaf4ea0b49c1dcbe65411489274297084d7"
    with allfiles.open(encoding="utf-8-sig") as f: rows=list(csv.DictReader(f))
    result["firstArchive"]=[entries(old,rows,"path"),sha(allfiles)]
    assert {r["path"].replace("\\","/") for r in rows}|{"all-files.csv"}=={p.relative_to(old).as_posix() for p in old.rglob("*") if p.is_file()}
    result["copiedIndependentOracleFiles"]=entries(work,[r for r in rows if r["path"].replace("\\","/").split("/")[0] in ("reference-v2","independent-g2-roots")],"path")
    with (repo/"docs/tasks/G2/files.csv").open(encoding="utf-8-sig") as f: rows=list(csv.DictReader(f))
    result["g2"]=entries(g2,rows,"path")
    prior=read(repo/"benchmarks/reports/N2/preflight.json")
    result["wheels"]=prior["wheels"]
    for line in prior["wheels"]:
        _,url,digest=line.split()
        assert sha(wheels/url.rsplit("/",1)[1])==digest
    inventory=read(old/"python-native-hashes.json")
    assert {Path(r["file"]).as_posix().lower() for r in inventory}=={
        x.relative_to(work).as_posix().lower() for x in (work/"env/Lib/site-packages").rglob("*") if x.suffix.lower() in (".dll",".pyd")}
    for row in inventory: assert sha(work/row["file"])==row["sha256"]
    result["nativePythonFiles"]=[len(inventory),sha(old/"python-native-hashes.json")]
    result["python"]=dict(base=sys.base_prefix,runtime=sys.version,venv=sha(Path(sys.executable)),
                          baseExe=sha(Path(sys.base_prefix)/"python.exe"),dll=sha(Path(sys.base_prefix)/"python311.dll"))
    result["os"]=platform.platform()
    result["sourceExportSha256"]=sha(work/"source.tar")
    result["nativeBuildInputs"]={}
    for p in (repo/"experiments/G3/native").rglob("*"):
        if p.is_file():
            rel=p.relative_to(repo)
            assert p.read_bytes().replace(b"\r\n",b"\n")==(work/"source"/rel).read_bytes().replace(b"\r\n",b"\n")
            result["nativeBuildInputs"][rel.as_posix()]=sha(work/"source"/rel)
    (work/"source-check.json").write_text(json.dumps(result,indent=1)+"\n")
    print("Sources verified",len(inventory),result["firstArchive"][0],result["g2"])

if __name__=="__main__":
    main(*map(Path,sys.argv[1:]))
