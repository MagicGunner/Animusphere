"""Index external binary observations and diagnose rank loss without re-solving."""
import hashlib
from pathlib import Path
import csv
import sys
from scipy.io import loadmat
import numpy as np
from score import groups
from report import table


def archive(p):
    out=p/'scored'
    bad=[]
    with (out/'inventory.csv').open() as f:
        for row in csv.DictReader(f):
            if row['mat_check']!='Rank':
                continue
            name=row['name']
            data=loadmat(p/'samples'/(name+'.mat'))
            n=int(row['end'])
            for s in groups(data['eight'].ravel()[:n]):
                if s.stop-s.start==1:
                    continue
                v=data['modes'][:,s]
                sv=np.linalg.svd(v/np.linalg.norm(v,axis=0),compute_uv=False)
                if sv[-1]<=sv[0]*1e-12:
                    bad.append(dict(name=name,start=s.start+1,end=s.stop,
                                    ratio=sv[-1]/sv[0],matResidual=row['mat_res'],
                                    alternateAngle=row['qz_angle']))
    table(out/'rank.csv',bad)
    files=[p/'managed.jsonl',p/'pairs.jsonl',*p.glob('*.mat'),p/'drivers/libs.json']
    for folder in ('in','samples','cert','matlab','drivers','scored'):
        files.extend(f for f in (p/folder).iterdir() if f.suffix in ('.mat','.npz'))
    records=[]
    for file in sorted(files):
        with file.open('rb') as h:
            records.append(dict(path=file.relative_to(p).as_posix(),bytes=file.stat().st_size,
                                sha256=hashlib.file_digest(h,'sha256').hexdigest()))
    table(out/'files.csv',records)
    print(len(records),'files',sum(row['bytes'] for row in records),'bytes')


if __name__=='__main__':
    archive(Path(sys.argv[1]))
