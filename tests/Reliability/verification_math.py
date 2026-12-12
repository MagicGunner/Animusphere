"""Independent exact rational and bitwise checks for the Release desktop matrix helpers."""

import base64
from fractions import Fraction
import hashlib
import json
import struct
import sys


def payload(row, key):
    return base64.b64decode(row[key], validate=True)


def unpack(row, key, size):
    return struct.unpack(f"<{size}d", payload(row, key))


def exact_product(a, b, n):
    return [sum(a[i*n+k] * b[k*n+j] for k in range(n)) for i in range(n) for j in range(n)]


def check_bound(row):
    n = 2 + row["id"] % 5
    a, b, c, value, error = (
        list(map(Fraction, unpack(row, key, n*n))) for key in ("a", "b", "c", "value", "error")
    )
    exact = exact_product(exact_product(a, b, n), c, n)
    ratios = []
    for index, (target, actual, bound) in enumerate(zip(exact, value, error, strict=True)):
        delta = abs(target - actual)
        if bound < delta:
            raise ValueError(f"TripleBound failed at case {row['id']}, entry {index}")
        ratios.append(delta / bound if bound else Fraction(0))
    return ratios


def check_product_and_hashes(row):
    n = row["width"]
    a = unpack(row, "a", 6*8)
    b = unpack(row, "b", 8*n)
    for key in ("value", "absolute"):
        actual = payload(row, key)
        for i in range(6):
            for j in range(n):
                scalar = 0.0
                for k in range(8):
                    x, y = a[i*8+k], b[k*n+j]
                    if x != 0.0:
                        # Force separate binary64 operations and retain the original summation order.
                        product = abs(x) * abs(y) if key == "absolute" else x * y
                        scalar += product
                offset = 8 * (i*n+j)
                if actual[offset:offset+8] != struct.pack("<d", scalar):
                    raise ValueError(f"{key} width {n} differs from scalar product at ({i}, {j})")

    columns = b"".join(struct.pack("<d", b[i*n+j]) for j in range(n) for i in range(8))
    for key, data in (("rows", payload(row, "b")), ("columns", columns)):
        if hashlib.sha256(data).hexdigest() != row[key]:
            raise ValueError(f"Streaming {key} hash mismatch at width {n}")


def main():
    ratios, cases, widths = [], [], []
    for line in sys.stdin:
        row = json.loads(line)
        if "id" in row:
            cases.append(row["id"])
            ratios.extend(check_bound(row))
        else:
            widths.append(row["width"])
            check_product_and_hashes(row)
    if cases != list(range(140)) or len(ratios) != 2520:
        raise ValueError("Missing or duplicated triple products")
    if widths != [1, 3, 4, 5, 7, 8, 9, 63, 64, 65, 84, 192, 240]:
        raise ValueError("Missing or duplicated SIMD/hash checks")
    print(json.dumps(dict(triples=len(cases), exactEntries=len(ratios),
                          maxErrorToBound=float(max(ratios)), scalarEntries=12*sum(widths),
                          sha256Checks=2*len(widths))))


if __name__ == "__main__":
    main()
