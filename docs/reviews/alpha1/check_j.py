"""Run on a disposable git archive only, with Python, SDK and package access."""
from pathlib import Path
import json, subprocess, math, struct
assert not Path(".git").exists()
f=Path("tests/Animusphere.Cufsm.Tests/J/FrozenMatlabBenchmarkTests.cs")
orig=f.read_bytes()
insert="""
        var (_, frozen) = ReadMeshAndStresses("pb",SectionTopologyKind.ClosedSingleLoop,
            root.GetProperty("nodePureBending1kNm"),root.GetProperty("elem"),steel.Id);
        var fixedStress = GlobalMatrixAssembler.Assemble(mesh,steel,frozen,
            LongitudinalExpansionSpec.ForPhysicalMember(3000.0,EndConditionKind.SimplySupported,[1,2,3])).Value!;
        foreach (var (name, system) in new[] { ("SS",ssBox), ("CC",ccBox), ("PB",pbBox), ("FIX",fixedStress) })
        foreach (var (key, matrix) in new[] { ("K",system.GlobalElasticStiffness), ("Kg",system.GlobalGeometricStiffness) })
        {
            using var w = new System.IO.BinaryWriter(System.IO.File.Create(System.IO.Path.Combine(
                System.Environment.GetEnvironmentVariable("AS_PROBE")!,name+key+".bin")));
            foreach (var x in matrix.ToStorageOrder(MatrixStorageOrder.ColumnMajor).Values.Span) w.Write(x);
        }
"""
import os, tempfile
out=Path(tempfile.mkdtemp())
try:
    anchor=b"        Assert.NotNull(pbBox.ReferenceStress);"
    assert orig.count(anchor)==1
    f.write_bytes(orig.replace(anchor,insert.encode()+anchor))
    subprocess.run(["dotnet","test","tests/Animusphere.Cufsm.Tests","-c","Release","--filter",
       "FullyQualifiedName~DerivedClosedBox_UniformCompression","-v:q"],check=True,env=dict(os.environ,AS_PROBE=str(out)))
finally:
    f.write_bytes(orig)
data=json.loads(Path("benchmarks/reports/N/box-input.json").read_bytes())
for name,folder,n in [('SS','ssUniformCompressionA200mm',32),('CC','ccUniformCompressionL3000mmM123',96),('PB','',96)]:
    for key in ['K','Kg']:
        def matrix(p):
            return struct.unpack(f'<{n*n}d',p.read_bytes())
        a=matrix(out/(name+key+'.bin'))
        if folder:
            b=matrix(Path('benchmarks/supplements/CR-v1')/folder/(key+'.bin'))
        else:
            b=[0.]*(n*n)
            for i,j,v in data['K' if key=='K' else 'G']:
                b[i+n*j]=float.fromhex(v)
        err=[x-y for x,y in zip(a,b)]
        diff=math.hypot(*err)/math.hypot(*b)
        asym=math.hypot(*(x-a[i%n*n+i//n] for i,x in enumerate(a)))/math.hypot(*a)
        print(name,key,'relFro',diff,'maxAbs',max(map(abs,err)),'asym',asym)
        assert diff<=1e-12
        if name=='PB' and key=='Kg':
            from fractions import Fraction
            def rank(block):
                m=[[Fraction(block[i+n*j]) for j in range(n)] for i in range(n)]
                h=0
                for col in range(n):
                    p=next((i for i in range(h,n) if m[i][col]),None)
                    if p is None: continue
                    m[h],m[p]=m[p],m[h]
                    for i in range(h+1,n):
                        if m[i][col]:
                            scale=m[i][col]/m[h][col]
                            m[i]=[x-scale*y for x,y in zip(m[i],m[h])]
                    h+=1
                return h
            print("PB exact binary64 Kg rank, J and MATLAB:",rank(a),rank(b))
        if name=='PB':
            from fractions import Fraction
            def inertia(block):
                m=[[Fraction(block[i+n*j]) for j in range(n)] for i in range(n)]
                assert all(m[i][j]==m[j][i] for i in range(n) for j in range(n))
                live=set(range(n))
                pos=neg=0
                while live:
                    h=next((i for i in sorted(live) if m[i][i]),None)
                    if h is None:
                        pair=next(((i,j) for i in live for j in live if m[i][j]),None)
                        if pair is None: break
                        h,j=pair
                        # invertible congruence replaces e_h by e_h + e_j
                        for i in live: m[h][i]+=m[j][i]
                        for i in live: m[i][h]+=m[i][j]
                    d=m[h][h]
                    pos+=int(d>0)
                    neg+=int(d<0)
                    live.remove(h)
                    affected=[i for i in live if m[i][h]]
                    for i in affected:
                        for j in affected: m[i][j]-=m[i][h]*m[h][j]/d
                return pos,neg,len(live)
            print('PB J inertia',key,inertia(a))
            fixed=matrix(out/("FIX"+key+".bin"))
            print("frozen stress J",key,"equal",fixed==a,"inertia",inertia(fixed))
            import hashlib
            for case in ["PB","FIX"]:
                print(case,key,hashlib.sha256((out/(case+key+".bin")).read_bytes()).hexdigest())
