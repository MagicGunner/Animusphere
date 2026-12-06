import csv,hashlib,os
from collections import Counter
from pathlib import Path
a=Path("D:/00-Code/Animusphere-Evidence/G2/8ce38ef")
source=Path(os.environ["TEMP"])/"Animusphere-G2-725b1e3"
def rows(path):
    with open(path,encoding="utf-8-sig",newline="") as f:
        return list(csv.DictReader(f))
core=rows("docs/tasks/G2/files.csv")
allfiles=rows(a/"_archive/payload.sha256.csv")
index={row["path"].replace("\\","/"):row for row in allfiles}
for data in (core, allfiles):
    print(len(data),sum(int(row["bytes"]) for row in data))
for row in core:
    assert index[row["path"]]["sha256"].lower()==row["sha256"].lower()
for row in allfiles:
    for root in (source,a):
        p=root/row["path"]
        assert p.stat().st_size==int(row["bytes"])
        with p.open("rb") as f:
            assert hashlib.file_digest(f,"sha256").hexdigest()==row["sha256"].lower()
print("Both copies verified")
data=rows("docs/tasks/G2/inventory.csv")
print(Counter((r["status"],r["choice"]) for r in data))
for r in data:
    if not r["choice"] or r["choice"]=="certificate":
        print(" ".join(r[c] for c in ("name","status","request","pos","neg","inf","end")).rstrip())
passed=[r for r in data if r["choice"]]
print("published",Counter(r["pub_check"] for r in passed))
print("max rel",max(float(r["pubRel"]) for r in passed if r["pubRel"]))
st=[r for r in data if r['name'].startswith('R40')]
print('R40',len(st),[sum(int(r[k]) for r in st) for k in ['pos','neg','end']])
selected={(r['name'],r['choice']) for r in data if r['choice'] in ['DSYGVD','VXN']}
scores=rows("docs/tasks/G2/scores.csv")
ok=[r for r in scores if (r['name'],r['method']) in selected]
assert len(ok)==len(selected)==161 and len(passed)==167 and len(data)==179
assert all(x["full"]==x["low"]=="Pass" for x in ok)
for key in ("full_rel","full_res","full_angle","full_loss"):
    print(key,max(float(x[key] or 0) for x in ok))
for r in st:
    if r["pub_check"]!="Pass":print("MATLAB vector comparison",r["name"],r["pub_check"])
assert len(core)==1037 and len(allfiles)==len(index)==2060
