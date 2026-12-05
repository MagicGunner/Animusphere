#!/usr/bin/env python3
"""
Independent A-01 Mathematical & Numerical Verification Script (Pure Python 3.11 stdlib)

Independently derives and verifies:
  1. Right-handed vector mechanics definitions of N, Mxx, Mzz, M11, M22 (compression positive).
  2. Principal axis angle theta = 0.5 * atan2(-2*Ixz, Ixx - Izz) in (-pi/2, pi/2],
     rad/deg conversion, all 4 quadrants (including Ixx < Izz and Ixz < 0), and equal-inertia degeneracy.
  3. Coordinate rotation [x1; z2] = R(theta) * [x-xc; z-zc], inertia & moment transformations,
     and rigid-body rotation invariance (+37 deg).
  4. Reference stresses on Asymmetric C, Asymmetric Z, Shallow-Wide Asymmetric Z,
     Closed Square Tube, and Rotated Closed Rectangular Tube.
  5. Axial compression, pure bending, biaxial bending, combined axial+biaxial bending,
     and restrained (unsymm=0) vs unrestrained (unsymm=1) parasitic moments.
  6. Stress integration back-calculation via:
       - exact thin-walled midline analytical strip formula,
       - 5-point Gauss-Legendre midline quadrature,
       - 5x5 2D finite-thickness solid-plate Gauss-Legendre quadrature (quantifying O(t^2) terms).
  7. Exact mathematical root cause & numerical audit of:
       - cufsm-git helpers/stresgen.m vs analysis/stresgen.m (M11 sign conflict),
       - cufsm-git interface/plasticbuild.m vs batchcufsm5.m / plasticbuild_cb.m (rad vs deg),
       - pyCUFSM pre/stresses.py & pre/cutwp.py (3 independent bugs: -M11, rad*pi/180, inverted/mutating restrained).
  8. Cross-comparison against fresh MATLAB R2026b outputs (results_matlab.json) and
     Task C frozen benchmark (benchmarks/fixtures/derived_asymmetric_z_a01/a01_report.json).
"""

from __future__ import annotations

import hashlib
import json
import math
from pathlib import Path
from typing import Any, Dict, List, Tuple


# 5-point Gauss-Legendre nodes & weights on [-1, 1]
GL5_X = (
    -0.906179845938663992797626878299,
    -0.538469310105683091036314420700,
     0.0,
     0.538469310105683091036314420700,
     0.906179845938663992797626878299,
)
GL5_W = (
    0.236926885056189087514264040720,
    0.478628670499366468041291514836,
    0.568888888888888888888888888889,
    0.478628670499366468041291514836,
    0.236926885056189087514264040720,
)


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    h.update(path.read_bytes())
    return h.hexdigest()


def compute_midline_properties(
    nodes_xz: List[Tuple[float, float]],
    elems: List[Tuple[int, int, float]],
) -> Dict[str, Any]:
    """First-principles thin-walled midline properties (zero thickness transverse inertia)."""
    area = 0.0
    ax = 0.0
    az = 0.0
    strip_data = []
    for u, v, t in elems:
        x1, z1 = nodes_xz[u]
        x2, z2 = nodes_xz[v]
        dx = x2 - x1
        dz = z2 - z1
        length = math.hypot(dx, dz)
        ai = length * t
        xm = 0.5 * (x1 + x2)
        zm = 0.5 * (z1 + z2)
        area += ai
        ax += ai * xm
        az += ai * zm
        strip_data.append((u, v, t, dx, dz, length, ai, xm, zm))

    xc = ax / area
    zc = az / area
    if abs(xc / math.sqrt(area)) < 1e-12:
        xc = 0.0
    if abs(zc / math.sqrt(area)) < 1e-12:
        zc = 0.0

    ixx = 0.0
    izz = 0.0
    ixz = 0.0
    for _, _, _, dx, dz, _, ai, xm, zm in strip_data:
        rx = xm - xc
        rz = zm - zc
        ixx += (dz * dz / 12.0 + rz * rz) * ai
        izz += (dx * dx / 12.0 + rx * rx) * ai
        ixz += (dx * dz / 12.0 + rx * rz) * ai

    if abs(ixz / (area * area)) < 1e-12:
        ixz = 0.0

    i_avg = 0.5 * (ixx + izz)
    mohr_r = math.hypot(0.5 * (ixx - izz), ixz)
    rel_spread = (2.0 * mohr_r / i_avg) if i_avg > 0.0 else 0.0
    has_unique_principal = rel_spread > 1e-10

    imag = 0.0 if ixz == 0.0 else -2.0 * ixz
    real = 0.0 if (ixx - izz) == 0.0 else (ixx - izz)
    theta_rad = 0.5 * math.atan2(imag, real)
    if theta_rad == 0.0:
        theta_rad = 0.0

    c = math.cos(theta_rad)
    s = math.sin(theta_rad)

    # Verify I11, I22, I12 directly by rotating coordinates
    i11_rot = 0.0
    i22_rot = 0.0
    i12_rot = 0.0
    for u, v, t, _, _, length, ai, _, _ in strip_data:
        rxa, rza = nodes_xz[u][0] - xc, nodes_xz[u][1] - zc
        rxb, rzb = nodes_xz[v][0] - xc, nodes_xz[v][1] - zc
        x1a, z2a = c * rxa + s * rza, -s * rxa + c * rza
        x1b, z2b = c * rxb + s * rzb, -s * rxb + c * rzb
        dx1, dz2 = x1b - x1a, z2b - z2a
        xm1, zm2 = 0.5 * (x1a + x1b), 0.5 * (z2a + z2b)
        i11_rot += (dz2 * dz2 / 12.0 + zm2 * zm2) * ai
        i22_rot += (dx1 * dx1 / 12.0 + xm1 * xm1) * ai
        i12_rot += (dx1 * dz2 / 12.0 + xm1 * zm2) * ai

    return {
        "A": area,
        "xcg": xc,
        "zcg": zc,
        "Ixx": ixx,
        "Izz": izz,
        "Ixz": ixz,
        "I_avg": i_avg,
        "mohr_R": mohr_r,
        "rel_spread": rel_spread,
        "hasUniquePrincipalAxis": has_unique_principal,
        "thetaRad": theta_rad,
        "thetaDeg": math.degrees(theta_rad),
        "I11": i_avg + mohr_r,
        "I22": i_avg - mohr_r,
        "I11_rot": i11_rot,
        "I22_rot": i22_rot,
        "I12_rot": i12_rot,
    }


def compute_solid_plate_properties_2d_gauss(
    nodes_xz: List[Tuple[float, float]],
    elems: List[Tuple[int, int, float]],
) -> Dict[str, float]:
    """
    2D 5x5 Gauss-Legendre integration over each strip modeled as a rectangle of length L and thickness t.
    Includes exact O(t^3) transverse thickness self-inertia (for comparison against cutwp_prop2 and grosprop).
    """
    area = 0.0
    ax = 0.0
    az = 0.0
    for u, v, t in elems:
        x1, z1 = nodes_xz[u]
        x2, z2 = nodes_xz[v]
        L = math.hypot(x2 - x1, z2 - z1)
        area += L * t
        ax += L * t * 0.5 * (x1 + x2)
        az += L * t * 0.5 * (z1 + z2)
    xc = ax / area
    zc = az / area

    ixx = 0.0
    izz = 0.0
    ixz = 0.0
    for u, v, t in elems:
        x1, z1 = nodes_xz[u]
        x2, z2 = nodes_xz[v]
        dx = x2 - x1
        dz = z2 - z1
        L = math.hypot(dx, dz)
        nx = -dz / L
        nz = dx / L
        jac = (L * 0.5) * (t * 0.5)
        for xi, wx in zip(GL5_X, GL5_W):
            s_param = 0.5 * (xi + 1.0)
            xm = x1 + s_param * dx
            zm = z1 + s_param * dz
            for eta, we in zip(GL5_X, GL5_W):
                n_off = 0.5 * t * eta
                rx = (xm + n_off * nx) - xc
                rz = (zm + n_off * nz) - zc
                w = wx * we * jac
                ixx += rz * rz * w
                izz += rx * rx * w
                ixz += rx * rz * w
    return {"A": area, "xcg": xc, "zcg": zc, "Ixx": ixx, "Izz": izz, "Ixz": ixz}


def eval_geom_stress(
    nodes_xz: List[Tuple[float, float]],
    props: Dict[str, Any],
    N: float,
    Mxx: float,
    Mzz: float,
    restrained: bool = False,
) -> List[float]:
    A = props["A"]
    xc, zc = props["xcg"], props["zcg"]
    Ixx, Izz = props["Ixx"], props["Izz"]
    Ixz = 0.0 if restrained else props["Ixz"]
    det = Ixx * Izz - Ixz * Ixz
    cx = -(Mzz * Ixx + Mxx * Ixz) / det
    cz = (Mzz * Ixz + Mxx * Izz) / det
    return [N / A + cx * (x - xc) + cz * (z - zc) for x, z in nodes_xz]


def eval_principal_stress(
    nodes_xz: List[Tuple[float, float]],
    props: Dict[str, Any],
    theta_rad: float,
    N: float,
    M11: float,
    M22: float,
    m11_sign: float = +1.0,
) -> List[float]:
    """
    First-principles principal-axis stress:
      sigma = N/A + (m11_sign) * M11 * z2 / I11 - M22 * x1 / I22
    Canonical right-handed vector mechanics requires m11_sign = +1.0.
    """
    A = props["A"]
    xc, zc = props["xcg"], props["zcg"]
    I11, I22 = props["I11"], props["I22"]
    c = math.cos(theta_rad)
    s = math.sin(theta_rad)
    out = []
    for x, z in nodes_xz:
        rx, rz = x - xc, z - zc
        x1 = c * rx + s * rz
        z2 = -s * rx + c * rz
        out.append(N / A + m11_sign * M11 * z2 / I11 - M22 * x1 / I22)
    return out


def back_calc_exact_midline(
    nodes_xz: List[Tuple[float, float]],
    elems: List[Tuple[int, int, float]],
    stresses: List[float],
    xc: float,
    zc: float,
    theta_rad: float,
) -> Dict[str, float]:
    c = math.cos(theta_rad)
    s = math.sin(theta_rad)
    P = Mxx = Mzz = M11 = M22 = 0.0
    for u, v, t in elems:
        rxa, rza = nodes_xz[u][0] - xc, nodes_xz[u][1] - zc
        rxb, rzb = nodes_xz[v][0] - xc, nodes_xz[v][1] - zc
        ai = math.hypot(rxb - rxa, rzb - rza) * t
        sa, sb = stresses[u], stresses[v]

        x1a, z2a = c * rxa + s * rza, -s * rxa + c * rza
        x1b, z2b = c * rxb + s * rzb, -s * rxb + c * rzb

        P += 0.5 * (sa + sb) * ai
        Mxx += ((sa * rza + sb * rzb) / 3.0 + (sa * rzb + sb * rza) / 6.0) * ai
        Mzz -= ((sa * rxa + sb * rxb) / 3.0 + (sa * rxb + sb * rxa) / 6.0) * ai
        M11 += ((sa * z2a + sb * z2b) / 3.0 + (sa * z2b + sb * z2a) / 6.0) * ai
        M22 -= ((sa * x1a + sb * x1b) / 3.0 + (sa * x1b + sb * x1a) / 6.0) * ai
    return {"P": P, "Mxx": Mxx, "Mzz": Mzz, "M11": M11, "M22": M22}


def back_calc_gauss5_midline(
    nodes_xz: List[Tuple[float, float]],
    elems: List[Tuple[int, int, float]],
    stresses: List[float],
    xc: float,
    zc: float,
    theta_rad: float,
) -> Dict[str, float]:
    c = math.cos(theta_rad)
    s = math.sin(theta_rad)
    P = Mxx = Mzz = M11 = M22 = 0.0
    for u, v, t in elems:
        rxa, rza = nodes_xz[u][0] - xc, nodes_xz[u][1] - zc
        rxb, rzb = nodes_xz[v][0] - xc, nodes_xz[v][1] - zc
        ai = math.hypot(rxb - rxa, rzb - rza) * t
        sa, sb = stresses[u], stresses[v]
        for xi, wi in zip(GL5_X, GL5_W):
            r = 0.5 * (xi + 1.0)
            w = 0.5 * wi * ai
            xq = (1.0 - r) * rxa + r * rxb
            zq = (1.0 - r) * rza + r * rzb
            sq = (1.0 - r) * sa + r * sb
            x1q = c * xq + s * zq
            z2q = -s * xq + c * zq
            P += sq * w
            Mxx += sq * zq * w
            Mzz -= sq * xq * w
            M11 += sq * z2q * w
            M22 -= sq * x1q * w
    return {"P": P, "Mxx": Mxx, "Mzz": Mzz, "M11": M11, "M22": M22}


def back_calc_2d_solid_plane_stress(
    nodes_xz: List[Tuple[float, float]],
    elems: List[Tuple[int, int, float]],
    props: Dict[str, Any],
    N: float,
    Mxx: float,
    Mzz: float,
) -> Dict[str, float]:
    """
    Evaluate linear planar stress field sigma(x, z) = N/A + cx*(x-xc) + cz*(z-zc)
    over the 2D finite-thickness rectangular strips (5x5 Gauss-Legendre),
    to quantify the O(t^2/L^2) discrepancy between thin-walled midline inertia
    and full 2D solid-plate integration.
    """
    A = props["A"]
    xc, zc = props["xcg"], props["zcg"]
    Ixx, Izz, Ixz = props["Ixx"], props["Izz"], props["Ixz"]
    det = Ixx * Izz - Ixz * Ixz
    cx = -(Mzz * Ixx + Mxx * Ixz) / det
    cz = (Mzz * Ixz + Mxx * Izz) / det

    P = Mxx_b = Mzz_b = 0.0
    for u, v, t in elems:
        x1, z1 = nodes_xz[u]
        x2, z2 = nodes_xz[v]
        dx, dz = x2 - x1, z2 - z1
        L = math.hypot(dx, dz)
        nx, nz = -dz / L, dx / L
        jac = (L * 0.5) * (t * 0.5)
        for xi, wx in zip(GL5_X, GL5_W):
            s_param = 0.5 * (xi + 1.0)
            xm, zm = x1 + s_param * dx, z1 + s_param * dz
            for eta, we in zip(GL5_X, GL5_W):
                n_off = 0.5 * t * eta
                rx = (xm + n_off * nx) - xc
                rz = (zm + n_off * nz) - zc
                sq = N / A + cx * rx + cz * rz
                w = wx * we * jac
                P += sq * w
                Mxx_b += sq * rz * w
                Mzz_b -= sq * rx * w
    return {"P": P, "Mxx": Mxx_b, "Mzz": Mzz_b}


def simulate_pycufsm_stresses(
    nodes_xz: List[Tuple[float, float]],
    props: Dict[str, Any],
    fy: float,
    M11: float,
    M22: float,
) -> Dict[str, Any]:
    """
    Exact faithful evaluation of pyCUFSM (commit 7e5a25ae) pycufsm/pre/cutwp.py + pre/stresses.py:
      - cutwp.prop2 returns sect_props['phi'] = theta (RADIANS) [cutwp.py:160,364]
      - stresses.yield_mp(restrained=False):
          Bug A: if restrained is False: sect_props['Ixy'] = 0  [stresses.py:37-38] (inverted + mutates dict!)
          uses phi = sect_props['phi'] (RADIANS)                [stresses.py:65]
      - stresses.stress_gen(forces={'M11': M11, 'M22': M22}):
          Bug B: phi = sect_props['phi'] * pi / 180             [stresses.py:134] (treats rad as deg!)
          Bug C: stress -= forces['M11'] * prin_coord[:,1]/I11  [stresses.py:140] (negated M11 like analysis/stresgen.m!)
    """
    # Exact pyCUFSM yield_mp(restrained=False) behavior:
    xc, zc = props["xcg"], props["zcg"]
    Ixx, Izz = props["Ixx"], props["Izz"]
    # Bug A: drops Ixy when restrained=False!
    s_mxx_bug = [-(0.0 * Ixx - 1.0 * Izz * (z - zc)) / (Izz * Ixx) for x, z in nodes_xz]
    Mxx_y_pycufsm_unr = fy / max(abs(v) for v in s_mxx_bug)

    # yield_mp uses phi directly in radians (correct unit for cutwp output)
    th_rad = props["thetaRad"]
    c, s = math.cos(th_rad), math.sin(th_rad)
    s_m11_y = [-1.0 * (-s * (x - xc) + c * (z - zc)) / props["I11"] for x, z in nodes_xz]
    M11_y_pycufsm = fy / max(abs(v) for v in s_m11_y)

    # Exact pyCUFSM stress_gen behavior when fed cutwp.prop2 output directly:
    phi_double_conv = th_rad * math.pi / 180.0  # Bug B
    cd, sd = math.cos(phi_double_conv), math.sin(phi_double_conv)
    stress_pycufsm = []
    for x, z in nodes_xz:
        rx, rz = x - xc, z - zc
        x1 = cd * rx + sd * rz
        z2 = -sd * rx + cd * rz
        # Bug C: minus sign on M11
        stress_pycufsm.append(-M11 * z2 / props["I11"] - M22 * x1 / props["I22"])

    return {
        "Mxx_y_yield_mp_restrainedFalse_bugA": Mxx_y_pycufsm_unr,
        "M11_y_yield_mp_radUsed": M11_y_pycufsm,
        "stress_gen_M11_doubleConvAndNegSign_bugBC": stress_pycufsm,
    }


def max_abs_diff(a: List[float], b: List[float]) -> float:
    return max(abs(x - y) for x, y in zip(a, b))


def main() -> None:
    script_dir = Path(__file__).resolve().parent
    repo_root = script_dir.parent.parent
    matlab_json_path = script_dir / "results_matlab.json"
    frozen_a01_path = repo_root / "benchmarks" / "fixtures" / "derived_asymmetric_z_a01" / "a01_report.json"
    out_path = script_dir / "results_independent.json"

    matlab_data = json.loads(matlab_json_path.read_text(encoding="utf-8"))
    frozen_a01 = json.loads(frozen_a01_path.read_text(encoding="utf-8"))

    pycufsm_root = Path("D:/00-Code/pyCUFSM")
    pycufsm_hashes = {
        rel: sha256_file(pycufsm_root / rel)
        for rel in ("pycufsm/pre/cutwp.py", "pycufsm/pre/stresses.py", "pycufsm/fsm.py")
    }

    summary: Dict[str, Any] = {
        "matlabVersion": matlab_data["matlabVersion"],
        "pycufsmFileHashes": pycufsm_hashes,
        "sections": [],
        "rotationInvarianceCheck": {},
        "frozenTaskCCrossCheck": {},
        "allAssertionsPassed": True,
    }

    sec_by_name: Dict[str, Dict[str, Any]] = {}
    indep_by_name: Dict[str, Dict[str, Any]] = {}

    for msec in matlab_data["sections"]:
        name = msec["name"]
        sec_by_name[name] = msec
        nodes_xz = [(float(row[1]), float(row[2])) for row in msec["node"]]
        elems = [(int(row[1]) - 1, int(row[2]) - 1, float(row[3])) for row in msec["elem"]]

        props = compute_midline_properties(nodes_xz, elems)
        solid2d = compute_solid_plate_properties_2d_gauss(nodes_xz, elems)
        indep_by_name[name] = {"nodes_xz": nodes_xz, "elems": elems, "props": props}

        mh = msec["propertiesHelpers"]
        mg = msec["propertiesGrosprop"]

        # Verify midline properties match MATLAB helpers/cutwp_prop2
        prop_diffs = {
            "A": abs(props["A"] - mh["A"]),
            "xcg": abs(props["xcg"] - mh["xcg"]),
            "zcg": abs(props["zcg"] - mh["zcg"]),
            "Ixx_rel": abs(props["Ixx"] - mh["Ixx"]) / max(abs(mh["Ixx"]), 1.0),
            "Izz_rel": abs(props["Izz"] - mh["Izz"]) / max(abs(mh["Izz"]), 1.0),
            "Ixz_abs": abs(props["Ixz"] - mh["Ixz"]),
            "I11_rel": abs(props["I11"] - mh["I11"]) / max(abs(mh["I11"]), 1.0),
            "I22_rel": abs(props["I22"] - mh["I22"]) / max(abs(mh["I22"]), 1.0),
            "I12_rot_rel": abs(props["I12_rot"]) / max(props["I11"], 1.0),
            "thetaDeg_diff": abs(props["thetaDeg"] - mh["thetaDeg"]),
        }
        assert prop_diffs["Ixx_rel"] < 1e-13, f"{name}: Ixx mismatch"
        assert prop_diffs["Izz_rel"] < 1e-13, f"{name}: Izz mismatch"
        assert prop_diffs["I11_rel"] < 1e-13, f"{name}: I11 mismatch"
        assert prop_diffs["I22_rel"] < 1e-13, f"{name}: I22 mismatch"
        assert prop_diffs["I12_rot_rel"] < 1e-14, f"{name}: I12_rot not zero!"
        if props["hasUniquePrincipalAxis"]:
            assert prop_diffs["thetaDeg_diff"] < 1e-12, f"{name}: thetaDeg mismatch"

        # Compare 2D solid-plate vs grosprop vs cutwp_prop2 (quantifying O(t^3) inertia)
        solid_vs_grosprop_Ixx_rel = abs(solid2d["Ixx"] - mg["Ixx"]) / mg["Ixx"]
        solid_vs_cutwp_Ixx_rel = abs(solid2d["Ixx"] - mh["Ixx"]) / mh["Ixx"]

        # Verify every load case
        lc_map = {lc["caseId"]: lc for lc in msec["loadCases"]}

        # 1) Geometric unrestrained Mxx, Mzz, biaxial, combined vs independent analytical
        s_axial = eval_geom_stress(nodes_xz, props, 1e5, 0.0, 0.0, False)
        s_mxx_u = eval_geom_stress(nodes_xz, props, 0.0, 1e6, 0.0, False)
        s_mxx_r = eval_geom_stress(nodes_xz, props, 0.0, 1e6, 0.0, True)
        s_mzz_u = eval_geom_stress(nodes_xz, props, 0.0, 0.0, 1e6, False)
        s_mzz_r = eval_geom_stress(nodes_xz, props, 0.0, 0.0, 1e6, True)
        s_biax_g = eval_geom_stress(nodes_xz, props, 0.0, 1.2e6, -0.5e6, False)
        s_comb_g = eval_geom_stress(nodes_xz, props, 8e4, 1.2e6, -0.5e6, False)

        # 2) Principal M11, M22, biaxial-equiv, combined-equiv (canonical +M11 vs analysis -M11)
        th_rad = mh["thetaRad"]  # exact theta used by MATLAB for this section
        s_m11_canon = eval_principal_stress(nodes_xz, props, th_rad, 0.0, 1e6, 0.0, +1.0)
        s_m11_neg = eval_principal_stress(nodes_xz, props, th_rad, 0.0, 1e6, 0.0, -1.0)
        s_m22_canon = eval_principal_stress(nodes_xz, props, th_rad, 0.0, 0.0, 1e6, +1.0)

        M11_eq = math.cos(th_rad) * 1.2e6 + math.sin(th_rad) * (-0.5e6)
        M22_eq = -math.sin(th_rad) * 1.2e6 + math.cos(th_rad) * (-0.5e6)
        s_biax_p_canon = eval_principal_stress(nodes_xz, props, th_rad, 0.0, M11_eq, M22_eq, +1.0)
        s_comb_p_canon = eval_principal_stress(nodes_xz, props, th_rad, 8e4, M11_eq, M22_eq, +1.0)

        # Assert exact agreement with MATLAB helpers/stresgen and analysis/stresgen
        assert max_abs_diff(s_axial, lc_map["axial_N"]["helpersStress"]) < 1e-12
        assert max_abs_diff(s_mxx_u, lc_map["geom_Mxx_unrestrained"]["helpersStress"]) < 1e-11
        assert max_abs_diff(s_mxx_r, lc_map["geom_Mxx_restrained"]["helpersStress"]) < 1e-11
        assert max_abs_diff(s_mzz_u, lc_map["geom_Mzz_unrestrained"]["helpersStress"]) < 1e-11
        assert max_abs_diff(s_mzz_r, lc_map["geom_Mzz_restrained"]["helpersStress"]) < 1e-11
        assert max_abs_diff(s_m11_canon, lc_map["prin_M11_deg"]["helpersStress"]) < 1e-11
        assert max_abs_diff(s_m11_neg, lc_map["prin_M11_deg"]["analysisStress"]) < 1e-11
        assert max_abs_diff(s_m22_canon, lc_map["prin_M22_deg"]["helpersStress"]) < 1e-11
        assert max_abs_diff(s_m22_canon, lc_map["prin_M22_deg"]["analysisStress"]) < 1e-11

        # Biaxial & Combined exact equivalence between geometric and principal frames!
        biax_equiv_helpers = max_abs_diff(
            lc_map["biaxial_geom"]["helpersStress"],
            lc_map["biaxial_prin_equiv"]["helpersStress"],
        )
        biax_equiv_analysis = max_abs_diff(
            lc_map["biaxial_geom"]["analysisStress"],
            lc_map["biaxial_prin_equiv"]["analysisStress"],
        )
        comb_equiv_helpers = max_abs_diff(
            lc_map["combined_geom"]["helpersStress"],
            lc_map["combined_prin_equiv"]["helpersStress"],
        )
        comb_equiv_analysis = max_abs_diff(
            lc_map["combined_geom"]["analysisStress"],
            lc_map["combined_prin_equiv"]["analysisStress"],
        )
        assert biax_equiv_helpers < 1e-11
        assert comb_equiv_helpers < 1e-11

        # Back-calculation checks (exact midline vs 5-pt Gauss-Legendre vs MATLAB Gauss-5)
        bc_comb_exact = back_calc_exact_midline(nodes_xz, elems, s_comb_p_canon, props["xcg"], props["zcg"], th_rad)
        bc_comb_gl5 = back_calc_gauss5_midline(nodes_xz, elems, s_comb_p_canon, props["xcg"], props["zcg"], th_rad)
        bc_comb_matlab = lc_map["combined_prin_equiv"]["helpersBackCalcGauss5"]
        for k in ("P", "Mxx", "Mzz", "M11", "M22"):
            assert abs(bc_comb_exact[k] - bc_comb_gl5[k]) < 1e-8
            assert abs(bc_comb_exact[k] - bc_comb_matlab[k]) < 1e-8
        assert abs(bc_comb_exact["P"] - 8e4) < 1e-9
        assert abs(bc_comb_exact["Mxx"] - 1.2e6) < 1e-8
        assert abs(bc_comb_exact["Mzz"] - (-0.5e6)) < 1e-8
        assert abs(bc_comb_exact["M11"] - M11_eq) < 1e-8
        assert abs(bc_comb_exact["M22"] - M22_eq) < 1e-8

        # Restrained bending exact closed-form parasitic moment check:
        # When unsymm=0 (Ixz dropped) and Mxx = +1e6, sigma = Mxx*(z-zc)/Ixx
        # -> back-calculated Mzz_parasitic = -int(Mxx*(z-zc)*(x-xc)/Ixx dA) = -Mxx * Ixz / Ixx !
        bc_mxx_r = back_calc_exact_midline(nodes_xz, elems, s_mxx_r, props["xcg"], props["zcg"], th_rad)
        expected_parasitic_mzz = -1e6 * props["Ixz"] / props["Ixx"]
        assert abs(bc_mxx_r["Mzz"] - expected_parasitic_mzz) < 1e-7

        bc_mzz_r = back_calc_exact_midline(nodes_xz, elems, s_mzz_r, props["xcg"], props["zcg"], th_rad)
        expected_parasitic_mxx = -1e6 * props["Ixz"] / props["Izz"]
        assert abs(bc_mzz_r["Mxx"] - expected_parasitic_mxx) < 1e-7

        # 2D finite-thickness solid-plate back-calculation (quantify O(t^2/L^2) thin-walled difference)
        bc_2d_solid_mxx = back_calc_2d_solid_plane_stress(nodes_xz, elems, props, 0.0, 1e6, 0.0)

        # pyCUFSM 3-bug audit on this section
        pyc_audit = simulate_pycufsm_stresses(nodes_xz, props, 345.0, 1e6, 0.0)
        pyc_m11_back = back_calc_exact_midline(
            nodes_xz, elems, pyc_audit["stress_gen_M11_doubleConvAndNegSign_bugBC"],
            props["xcg"], props["zcg"], th_rad,
        )

        # Helpers vs Analysis M11 max diff & exact -1 sum check
        sH_m11 = lc_map["prin_M11_deg"]["helpersStress"]
        sA_m11 = lc_map["prin_M11_deg"]["analysisStress"]
        m11_max_sum = max(abs(a + b) for a, b in zip(sH_m11, sA_m11))
        assert m11_max_sum < 1e-13

        # Raw rad-as-deg bug error
        sH_rad = lc_map["prin_M11_rawRadBug"]["helpersStress"]
        rad_bug_max_stress_err = max_abs_diff(sH_m11, sH_rad)
        rad_bug_back = lc_map["prin_M11_rawRadBug"]["helpersBackCalcGauss5"]

        sec_entry = {
            "name": name,
            "topology": msec["topology"],
            "props": props,
            "propDiffsVsMatlab": prop_diffs,
            "solid2D_vs_grosprop_Ixx_rel": solid_vs_grosprop_Ixx_rel,
            "solid2D_vs_cutwp_Ixx_rel": solid_vs_cutwp_Ixx_rel,
            "solid2D_Mxx1e6_backCalc": bc_2d_solid_mxx,
            "m11_helpers_vs_analysis": {
                "maxAbsDiffMpa": max_abs_diff(sH_m11, sA_m11),
                "maxAbsSumMpa": m11_max_sum,
                "helpersBackM11": lc_map["prin_M11_deg"]["helpersBackCalcGauss5"]["M11"],
                "analysisBackM11": lc_map["prin_M11_deg"]["analysisBackCalcGauss5"]["M11"],
            },
            "biaxialRoundtripMaxDiffMpa": {
                "helpers": biax_equiv_helpers,
                "analysis": biax_equiv_analysis,
                "analysisBackMxx": lc_map["biaxial_prin_equiv"]["analysisBackCalcGauss5"]["Mxx"],
                "analysisBackMzz": lc_map["biaxial_prin_equiv"]["analysisBackCalcGauss5"]["Mzz"],
            },
            "combinedRoundtripMaxDiffMpa": {
                "helpers": comb_equiv_helpers,
                "analysis": comb_equiv_analysis,
            },
            "restrainedParasiticMoments": {
                "appliedMxx1e6_backMzz": bc_mxx_r["Mzz"],
                "closedForm_minusMxxIxzOverIxx": expected_parasitic_mzz,
                "appliedMzz1e6_backMxx": bc_mzz_r["Mxx"],
                "closedForm_minusMzzIxzOverIzz": expected_parasitic_mxx,
            },
            "radAsDegBug": {
                "maxStressErrMpa": rad_bug_max_stress_err,
                "backM11": rad_bug_back["M11"],
                "backM22_spurious": rad_bug_back["M22"],
                "m11RelErrPct": (rad_bug_back["M11"] - 1e6) / 1e6 * 100.0,
                "yieldMP_M11y_relErrPct": (msec["yieldMP"]["helpersRawRadBug"]["M11_y"] - msec["yieldMP"]["helpersDeg"]["M11_y"]) / msec["yieldMP"]["helpersDeg"]["M11_y"] * 100.0,
                "yieldMP_M22y_relErrPct": (msec["yieldMP"]["helpersRawRadBug"]["M22_y"] - msec["yieldMP"]["helpersDeg"]["M22_y"]) / msec["yieldMP"]["helpersDeg"]["M22_y"] * 100.0,
            },
            "pyCUFSM_Audit": {
                "trueUnrestrained_Mxx_y": msec["yieldMP"]["helpersDeg"]["Mxx_y"],
                "pyCUFSM_yield_mp_restrainedFalse_Mxx_y": pyc_audit["Mxx_y_yield_mp_restrainedFalse_bugA"],
                "pyCUFSM_yield_mp_Mxx_y_relErrPct": (pyc_audit["Mxx_y_yield_mp_restrainedFalse_bugA"] - msec["yieldMP"]["helpersDeg"]["Mxx_y"]) / msec["yieldMP"]["helpersDeg"]["Mxx_y"] * 100.0,
                "pyCUFSM_stress_gen_M11_backM11": pyc_m11_back["M11"],
                "pyCUFSM_stress_gen_M11_backM22": pyc_m11_back["M22"],
                "pyCUFSM_stress_gen_M11_maxErrMpa": max_abs_diff(s_m11_canon, pyc_audit["stress_gen_M11_doubleConvAndNegSign_bugBC"]),
            },
        }
        summary["sections"].append(sec_entry)

    # ------------------------------------------------------------------
    # Rigid-body rotation invariance check: AsymmetricC vs AsymmetricC_Rot37deg
    # ------------------------------------------------------------------
    c0 = sec_by_name["AsymmetricC_200x90x50x2"]
    c37 = sec_by_name["AsymmetricC_200x90x50x2_Rot37deg"]
    lc0 = {lc["caseId"]: lc for lc in c0["loadCases"]}
    lc37 = {lc["caseId"]: lc for lc in c37["loadCases"]}

    th0 = c0["propertiesHelpers"]["thetaDeg"]
    th37 = c37["propertiesHelpers"]["thetaDeg"]
    # theta_rot should equal theta0 + 37 deg (mod 180 deg)
    dtheta = ((th37 - (th0 + 37.0)) + 90.0) % 180.0 - 90.0
    m11_rot_diff = max_abs_diff(lc0["prin_M11_deg"]["helpersStress"], lc37["prin_M11_deg"]["helpersStress"])
    m22_rot_diff = max_abs_diff(lc0["prin_M22_deg"]["helpersStress"], lc37["prin_M22_deg"]["helpersStress"])
    assert abs(dtheta) < 1e-12
    assert m11_rot_diff < 1e-12
    assert m22_rot_diff < 1e-12

    # Also check ClosedRectTube_200x100x4_Rot30deg exact analytical theta = +30 deg!
    rect30 = sec_by_name["ClosedRectTube_200x100x4_Rot30deg"]
    rect_theta_err = abs(rect30["propertiesHelpers"]["thetaDeg"] - 30.0)
    assert rect_theta_err < 1e-12

    summary["rotationInvarianceCheck"] = {
        "AsymmetricC_theta0_deg": th0,
        "AsymmetricC_thetaRot37_deg": th37,
        "thetaShiftError_deg": dtheta,
        "I11_relDiff": abs(c37["propertiesHelpers"]["I11"] - c0["propertiesHelpers"]["I11"]) / c0["propertiesHelpers"]["I11"],
        "I22_relDiff": abs(c37["propertiesHelpers"]["I22"] - c0["propertiesHelpers"]["I22"]) / c0["propertiesHelpers"]["I22"],
        "M11_nodalStressMaxDiff_Mpa": m11_rot_diff,
        "M22_nodalStressMaxDiff_Mpa": m22_rot_diff,
        "ClosedRectTube_Rot30_thetaDeg": rect30["propertiesHelpers"]["thetaDeg"],
        "ClosedRectTube_Rot30_thetaErr_deg": rect_theta_err,
    }

    # ------------------------------------------------------------------
    # Cross-check against Task C frozen a01_report.json
    # ------------------------------------------------------------------
    z_fresh = sec_by_name["AsymmetricZ_200x80x60x2"]
    z_lc = {lc["caseId"]: lc for lc in z_fresh["loadCases"]}
    frozen_sc = {sc["scenarioId"]: sc for sc in frozen_a01["scenarios"]}

    cross_diffs = {
        "Mxx_unr_helpers": max_abs_diff(z_lc["geom_Mxx_unrestrained"]["helpersStress"], frozen_sc["centroidal_Mxx_unrestrained_helpers"]["nodalStresses"]),
        "M11_helpers": max_abs_diff(z_lc["prin_M11_deg"]["helpersStress"], frozen_sc["principal_M11_deg_helpers"]["nodalStresses"]),
        "M11_analysis": max_abs_diff(z_lc["prin_M11_deg"]["analysisStress"], frozen_sc["principal_M11_deg_analysis"]["nodalStresses"]),
        "M22_helpers": max_abs_diff(z_lc["prin_M22_deg"]["helpersStress"], frozen_sc["principal_M22_deg_helpers"]["nodalStresses"]),
        "M11_rawRadBug": max_abs_diff(z_lc["prin_M11_rawRadBug"]["helpersStress"], frozen_sc["principal_M11_rawRad_helpers"]["nodalStresses"]),
    }
    for k, v in cross_diffs.items():
        assert v < 1e-12, f"Frozen Task C mismatch on {k}: {v}"
    summary["frozenTaskCCrossCheck"] = cross_diffs
    summary["specialChecksFromMatlab"] = matlab_data["specialChecks"]

    out_path.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")

    # Print concise audit summary to stdout
    print("=== A-01 INDEPENDENT VERIFICATION SUMMARY ===")
    print(f"MATLAB: {matlab_data['matlabVersion']} | All assertions PASSED.")
    for s in summary["sections"]:
        p = s["props"]
        print(
            f"\n[{s['name']}] ({s['topology']}): A={p['A']:.2f}, Ixx={p['Ixx']:.6e}, Izz={p['Izz']:.6e}, "
            f"Ixz={p['Ixz']:+.6e}, theta={p['thetaDeg']:+.6f} deg (unique={p['hasUniquePrincipalAxis']})"
        )
        print(
            f"  I11={p['I11']:.6e}, I22={p['I22']:.6e}, |I12_rot|/I11={s['propDiffsVsMatlab']['I12_rot_rel']:.2e}, "
            f"solid2D_vs_cutwp_Ixx={s['solid2D_vs_cutwp_Ixx_rel']*100:.4f}%"
        )
        print(
            f"  M11 helpers vs analysis: maxDiff={s['m11_helpers_vs_analysis']['maxAbsDiffMpa']:.6f} MPa, "
            f"backM11_H={s['m11_helpers_vs_analysis']['helpersBackM11']:+.2f}, backM11_A={s['m11_helpers_vs_analysis']['analysisBackM11']:+.2f}"
        )
        print(
            f"  Biaxial roundtrip maxDiff: helpers={s['biaxialRoundtripMaxDiffMpa']['helpers']:.2e} MPa, "
            f"analysis={s['biaxialRoundtripMaxDiffMpa']['analysis']:.6f} MPa"
        )
        print(
            f"  Restrained Mxx=1e6 parasitic Mzz={s['restrainedParasiticMoments']['appliedMxx1e6_backMzz']:+.2f} N*mm | "
            f"Rad-as-deg M11 err={s['radAsDegBug']['m11RelErrPct']:+.3f}%, spurious M22={s['radAsDegBug']['backM22_spurious']:+.2f}"
        )
        print(
            f"  pyCUFSM audit: yield_mp(restrained=False) Mxx_y err={s['pyCUFSM_Audit']['pyCUFSM_yield_mp_Mxx_y_relErrPct']:+.2f}%, "
            f"stress_gen(M11=1e6) backM11={s['pyCUFSM_Audit']['pyCUFSM_stress_gen_M11_backM11']:+.2f}, "
            f"backM22={s['pyCUFSM_Audit']['pyCUFSM_stress_gen_M11_backM22']:+.2f}, maxErr={s['pyCUFSM_Audit']['pyCUFSM_stress_gen_M11_maxErrMpa']:.4f} MPa"
        )
    print("\nRotation invariance:", json.dumps(summary["rotationInvarianceCheck"], indent=2))
    print("Special checks:", json.dumps(summary["specialChecksFromMatlab"], indent=2))
    print("Frozen Task C cross-check max diffs (MPa):", json.dumps(summary["frozenTaskCCrossCheck"], indent=2))
    print(f"Wrote: {out_path}")


if __name__ == "__main__":
    main()
