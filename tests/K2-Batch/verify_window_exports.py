"""Compare the CSV and XLSX saved from the packaged batch window."""
import csv
import hashlib
import json
import sys
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree as ET
from zipfile import ZipFile

SHEET_NS = {"s": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}


def read_xlsx(path):
    with ZipFile(path) as archive:
        assert archive.testzip() is None
        sheet = ET.fromstring(archive.read("xl/worksheets/sheet1.xml"))
    assert not sheet.findall(".//s:f", SHEET_NS)
    table = []
    for row in sheet.findall("s:sheetData/s:row", SHEET_NS):
        cells = []
        for cell in row:
            value = "".join(cell.itertext())
            if cell.get("t") == "b":
                value = "True" if value == "1" else "False"
            cells.append(value)
        table.append(cells)
    return table


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def main(directory):
    csv_path = directory / "Animusphere-batch.csv"
    xlsx_path = directory / "Animusphere-batch.xlsx"
    with csv_path.open(encoding="utf-8-sig", newline="") as source:
        table = list(csv.reader(source))
    assert table == read_xlsx(xlsx_path)
    header, *rows = table
    cases = {}
    certified_rows = 0
    for row in rows:
        data = dict(zip(header, row, strict=True))
        assert data["PhysicalMemberLengthMm"] and not data["HalfWavelengthMm"]
        previous = cases.setdefault(data["CaseId"], data)
        assert previous["InputHash"] == data["InputHash"]
        assert previous["ExecutionStatus"] == data["ExecutionStatus"]
        if data["ExecutionStatus"] == "Completed":
            assert data["NumericalCertification"] == "Passed"
            assert data["PointStatus"] == "CertifiedModes"
            assert data["EndCondition"] == "SimplySupportedClamped"
            assert data["ClassificationStatus"] == "Unclassified"
            assert float(data["LoadFactorLambda"]) > 0
            certified_rows += 1
        else:
            assert "K2.NotSupported" in data["Diagnostics"] and not data["LoadFactorLambda"]
    tally = Counter(item["ExecutionStatus"] for item in cases.values())
    assert tally == {"Completed": 5, "Failed": 5}, tally
    assert certified_rows >= 15
    assert len(set(item["InputHash"] for item in cases.values())) == 10
    fixed = next(item for key, item in cases.items() if "member-sc-fixed-z" in key)
    assert fixed["PhysicalMemberLengthMm"] == "1200" and fixed["LongitudinalTerms"] == "1 2"
    assert fixed["SubmittedFixedAxialN"] == fixed["ActualFixedAxialN"] == "1000"
    assert float(fixed["ActualReferenceMzNmm"]) > 0
    cancelled_path = directory / "cancelled" / csv_path.name
    with cancelled_path.open(encoding="utf-8-sig", newline="") as source:
        cancelled_cases = {
            row["CaseId"]: row for row in csv.DictReader(source)
        }
    cancelled_tally = Counter(item["ExecutionStatus"] for item in cancelled_cases.values())
    assert len(cancelled_cases) == 19 and cancelled_tally["Completed"] and cancelled_tally["Cancelled"]
    assert all(not row["LoadFactorLambda"] for row in cancelled_cases.values()
               if row["ExecutionStatus"] == "Cancelled")
    print(json.dumps({
        "cancelled_run": cancelled_tally,
        "cancelled_csv_sha256": digest(cancelled_path),
        "cases": tally,
        "mode_rows": certified_rows,
        "data_rows": len(rows),
        "fixed_case": fixed,
        "csv_sha256": digest(csv_path),
        "xlsx_sha256": digest(xlsx_path),
    }, indent=2))


if __name__ == "__main__":
    main(Path(sys.argv[1]))
