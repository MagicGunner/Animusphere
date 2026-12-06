"""Validate an internal unpacked Alpha delivery against ZIP and the checkout."""
from pathlib import Path
import sys, json, hashlib, zipfile
out=Path(sys.argv[1])
def sha(file):
    with file.open('rb') as f:
        return hashlib.file_digest(f,'sha256').hexdigest()
z=Path(str(out)+'.zip')
assert sha(z)==Path(str(z)+'.sha256').read_text().strip()
with zipfile.ZipFile(z) as arc:
    rows=(out/'SHA256SUMS').read_bytes()
    assert rows==arc.read('SHA256SUMS')
    files={}
    for row in rows.decode('utf-8-sig').splitlines():
        h,key=row.split('  ',1)
        assert key not in files and (out/key).resolve().is_relative_to(out.resolve())
        files[key]=h
        assert sha(out/key)==h
        with arc.open(key) as f:
            assert hashlib.file_digest(f,'sha256').hexdigest()==h
    assert len(files)+1==len(arc.namelist())
for folder in ['fixtures','supplements/CR-v1','candidates/FC-B-v0']:
    p=Path('benchmarks')/folder
    records=json.loads((p/'manifest.json').read_bytes())['files']
    for v in records:
        path=p/v['path']
        assert sha(path)==v['sha256'].lower() and path.stat().st_size==v['bytes']
        if folder=='fixtures' and v['path'].startswith('official_batchcufsm5/'):
            assert sha(out/path)==sha(path)
    print(folder,len(records))
print(len(files),z.stat().st_size,sha(z))
