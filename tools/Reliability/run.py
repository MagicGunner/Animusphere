"""One fresh process per configuration, serial runs, JSON written even on guarded timeout."""
import subprocess
import sys
from pathlib import Path

folder = Path("artifacts") / sys.argv[1]
exe = folder / "src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.exe"
for spec in sys.argv[2:]:
    name, count, k, mode = spec.split("-")
    file = folder / (spec + ".json")
    print("Running", file, flush=True)
    subprocess.run([exe, "--bench", name, count, k, mode, file], check=True)
