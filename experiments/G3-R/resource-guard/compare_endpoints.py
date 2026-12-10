"""Compare the current endpoints with the canonical stream from the archived N2 round-2 evidence."""
import hashlib
import json
import sys
from fractions import Fraction
from pathlib import Path


def main(envelopes, reference):
    expected = json.loads(reference.read_text(encoding="utf-8"))
    files = list(envelopes.glob("envelope_*.json")) + list((envelopes / "g2_envelopes").glob("*.json"))
    digest = hashlib.sha256()
    endpoints = long_endpoints = 0
    for path in sorted(files):
        name = path.stem.removeprefix("envelope_")
        cert = json.loads(path.read_text(encoding="utf-8-sig"))["Certification"]
        for component in cert["Components"]:
            if component["Kind"] == "inf":
                continue
            for side in ("Lo", "Hi"):
                raw = component["ExactLambda" + side + "Rational"]
                value = Fraction(raw)
                if str(value) != raw:
                    raise ValueError(f"Noncanonical endpoint in {name}")
                binary = Fraction.from_float(component["Lambda" + side])
                if (side == "Lo" and binary > value) or (side == "Hi" and binary < value):
                    raise ValueError(f"Inward-rounded endpoint in {name}")
                digest.update(f"{name}\t{side}\t{value.numerator}\t{value.denominator}\n".encode("ascii"))
                endpoints += 1
                long_endpoints += len(raw) > 80
    matched = (len(files) == 192 and endpoints == expected["counts"]["endpoints"] == 44164
               and long_endpoints == expected["counts"]["longerThan80"] and not expected["unmatched"]
               and digest.hexdigest() == expected["canonicalStreamSha256"])
    print(json.dumps(dict(envelopes=len(files), endpoints=endpoints, longerThan80=long_endpoints,
                          canonicalStreamSha256=digest.hexdigest(), matched=matched)))
    return 0 if matched else 1


if __name__ == "__main__":
    sys.exit(main(*map(Path, sys.argv[1:])))
