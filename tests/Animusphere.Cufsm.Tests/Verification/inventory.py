"""Provisional N identifiers for the standard grid in docs/06-validation."""
from itertools import product
from collections import Counter
from compare import metadata


def inventory():
    rows = []
    for load in ("Mx","P","R05","R10","R20"):
        thickness = range(20,61) if load=="Mx" else (20,40,60)
        lengths = range(3000,9001,1000) if load=="Mx" else (3000,6000,9000)
        for t,l,bc in product(thickness,lengths,("SS","CC","SC")):
            pilot = load=="Mx" and t in (20,40,60) and l in (3000,6000,9000)
            key = f"ST170-R40-t{t}-L{l}-{bc}-{load}"
            rows.append((key,load,int(pilot)))
    metadata(969,len({r[0] for r in rows}))
    metadata(27,sum(r[2] for r in rows))
    metadata(dict(Mx=861,P=27,R05=27,R10=27,R20=27),dict(Counter(r[1] for r in rows)))
    print("id pilot Win-x64 Linux-x64 macOS-arm64 solve convergence engineering classification display evidence")
    for key,_,pilot in rows:
        print(key,pilot,"Blocked Blocked Blocked NotRun NotRun NotRun Blocked Blocked docs/tasks/N/README.md")


if __name__ == "__main__":
    inventory()
