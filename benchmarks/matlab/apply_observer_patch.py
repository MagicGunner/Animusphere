#!/usr/bin/env python3
"""Apply minimal, auditable patches to isolated CUFSM copies outside the repo.

Never touches the read-only upstream CUFSM repository.
Supports:
  1. location-only patch for examples/batchcufsm5.m (used for both orig_copy and obs_copy)
  2. read-only observation hook for analysis/stripmain.m (used only for obs_copy)
Outputs unified diffs (with <ISOLATED_CUFSM_ROOT> placeholder) for auditability.
"""

from __future__ import annotations

import argparse
import difflib
from pathlib import Path
import sys

ORIG_LOCATION_LINE = (
    "location=['/Users/bschafer/Dropbox (CEDJHU)/Ben/CUFSM/cufsm-git/cufsm-git/']; "
    "%change this line to your own path"
)


def patch_batchcufsm5_location(
    target_file: Path,
    isolated_root_posix: str,
    diff_out: Path | None = None,
) -> None:
    raw = target_file.read_text(encoding="utf-8")
    eol = "\r\n" if "\r\n" in raw else "\n"
    lines = raw.splitlines(keepends=True)

    replaced = False
    new_lines: list[str] = []
    sanitized_lines: list[str] = []
    for line in lines:
        stripped = line.rstrip("\r\n")
        if stripped == ORIG_LOCATION_LINE:
            if replaced:
                raise RuntimeError("Unexpected duplicate location line in batchcufsm5.m")
            new_line = (
                f"location=['{isolated_root_posix}/']; "
                "%isolated copy path patched by Animusphere Task C"
                + eol
            )
            sanitized_line = (
                "location=['<ISOLATED_CUFSM_ROOT>/']; "
                "%isolated copy path patched by Animusphere Task C"
                + eol
            )
            new_lines.append(new_line)
            sanitized_lines.append(sanitized_line)
            replaced = True
        else:
            new_lines.append(line)
            sanitized_lines.append(line)

    if not replaced:
        raise RuntimeError(
            f"Expected exact upstream location line not found in {target_file}"
        )

    target_file.write_text("".join(new_lines), encoding="utf-8")

    if diff_out is not None:
        diff_out.parent.mkdir(parents=True, exist_ok=True)
        diff = "".join(
            difflib.unified_diff(
                [ln.rstrip("\r\n") + "\n" for ln in lines],
                [ln.rstrip("\r\n") + "\n" for ln in sanitized_lines],
                fromfile="a/examples/batchcufsm5.m",
                tofile="b/examples/batchcufsm5.m",
                n=3,
            )
        )
        diff_out.write_text(diff, encoding="utf-8", newline="\n")


def patch_stripmain_observer(
    target_file: Path,
    diff_out: Path | None = None,
) -> None:
    raw = target_file.read_text(encoding="utf-8")
    eol = "\r\n" if "\r\n" in raw else "\n"
    orig_lines = raw.splitlines(keepends=True)

    # Exact anchor replacements (strictly read-only observation hooks;
    # zero mutation of solver variables, matrices, RNG state, or outputs).
    hooks = [
        (
            "[elprop]=elemprop(node,elem,nnodes,nelems);",
            (
                "[elprop]=elemprop(node,elem,nnodes,nelems);" + eol
                + "global ANIMUSPHERE_OBS" + eol
                + "if isstruct(ANIMUSPHERE_OBS) && isfield(ANIMUSPHERE_OBS,'enabled') && ANIMUSPHERE_OBS.enabled" + eol
                + "    ANIMUSPHERE_OBS.meta.nnodes = nnodes;" + eol
                + "    ANIMUSPHERE_OBS.meta.nelems = nelems;" + eol
                + "    ANIMUSPHERE_OBS.meta.nlengths = nlengths;" + eol
                + "    ANIMUSPHERE_OBS.meta.m_all_sorted = m_all;" + eol
                + "    ANIMUSPHERE_OBS.meta.BCFlag = BCFlag;" + eol
                + "    ANIMUSPHERE_OBS.meta.elprop = elprop;" + eol
                + "    ANIMUSPHERE_OBS.meta.BC = BC;" + eol
                + "    ANIMUSPHERE_OBS.probes = struct('length_index',{},'a',{},'m_a',{},'elements',{},'K',{},'Kg',{},'R',{},'Kff',{},'Kgff',{},'N_req',{},'lf_raw',{},'modes_raw',{},'kept_index',{},'num_pos_modes',{},'nummodes',{},'lf_final',{},'mode_prenorm',{},'mode_final',{},'norm_pivot_index',{});" + eol
                + "end"
            ),
        ),
        (
            "\t\t\t[K,Kg]=assemble(K,Kg,k,kg,nodei,nodej,nnodes,m_a);",
            (
                "\t\t\t[K,Kg]=assemble(K,Kg,k,kg,nodei,nodej,nnodes,m_a);" + eol
                + "\t\t\tif isstruct(ANIMUSPHERE_OBS) && isfield(ANIMUSPHERE_OBS,'enabled') && ANIMUSPHERE_OBS.enabled && any(l == ANIMUSPHERE_OBS.probe_indices) && any(i == ANIMUSPHERE_OBS.probe_elems)" + eol
                + "\t\t\t\tanim_pidx = find(l == ANIMUSPHERE_OBS.probe_indices, 1);" + eol
                + "\t\t\t\tanim_eidx = find(i == ANIMUSPHERE_OBS.probe_elems, 1);" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).length_index = l;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).a = a;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).m_a = m_a;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).elem_index = i;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).nodei = nodei;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).nodej = nodej;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).t = t;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).b = b;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).alpha = alpha;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).Ty1 = Ty1;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).Ty2 = Ty2;" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).k_l = full(k_l);" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).kg_l = full(kg_l);" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).k = full(k);" + eol
                + "\t\t\t\tANIMUSPHERE_OBS.probes(anim_pidx).elements(anim_eidx).kg = full(kg);" + eol
                + "\t\t\tend"
            ),
        ),
        (
            "    [modes,lf]=eigs(Kff,(Kgff+Kgff')/2,N,'SM','Display',0);",
            (
                "    [modes,lf]=eigs(Kff,(Kgff+Kgff')/2,N,'SM','Display',0);" + eol
                + "    if isstruct(ANIMUSPHERE_OBS) && isfield(ANIMUSPHERE_OBS,'enabled') && ANIMUSPHERE_OBS.enabled && any(l == ANIMUSPHERE_OBS.probe_indices)" + eol
                + "        anim_pidx = find(l == ANIMUSPHERE_OBS.probe_indices, 1);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).length_index = l;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).a = a;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).m_a = m_a;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).K = full(K);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).Kg = full(Kg);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).R = full(R);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).Kff = full(Kff);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).Kgff = full(Kgff);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).N_req = N;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).lf_raw = diag(lf);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).modes_raw = modes;" + eol
                + "    end"
            ),
        ),
        (
            "    mode=R*modes;",
            (
                "    mode=R*modes;" + eol
                + "    if isstruct(ANIMUSPHERE_OBS) && isfield(ANIMUSPHERE_OBS,'enabled') && ANIMUSPHERE_OBS.enabled && any(l == ANIMUSPHERE_OBS.probe_indices)" + eol
                + "        anim_pidx = find(l == ANIMUSPHERE_OBS.probe_indices, 1);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).kept_index = index;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).num_pos_modes = num_pos_modes;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).nummodes = nummodes;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).lf_final = lf;" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).mode_prenorm = mode;" + eol
                + "    end"
            ),
        ),
        (
            "    shapes{l}=mode;",
            (
                "    shapes{l}=mode;" + eol
                + "    if isstruct(ANIMUSPHERE_OBS) && isfield(ANIMUSPHERE_OBS,'enabled') && ANIMUSPHERE_OBS.enabled && any(l == ANIMUSPHERE_OBS.probe_indices)" + eol
                + "        anim_pidx = find(l == ANIMUSPHERE_OBS.probe_indices, 1);" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).mode_final = mode;" + eol
                + "        anim_pivots = zeros(1, nummodes);" + eol
                + "        for anim_j = 1:nummodes" + eol
                + "            anim_pre = ANIMUSPHERE_OBS.probes(anim_pidx).mode_prenorm(:, anim_j);" + eol
                + "            anim_mi = find(abs(anim_pre) == max(abs(anim_pre)));" + eol
                + "            anim_pivots(anim_j) = anim_mi(1);" + eol
                + "        end" + eol
                + "        ANIMUSPHERE_OBS.probes(anim_pidx).norm_pivot_index = anim_pivots;" + eol
                + "    end"
            ),
        ),
    ]

    patched = raw
    for anchor, replacement in hooks:
        count = patched.count(anchor)
        if count != 1:
            raise RuntimeError(
                f"Expected anchor once in {target_file}, found {count}: {anchor!r}"
            )
        patched = patched.replace(anchor, replacement, 1)

    target_file.write_text(patched, encoding="utf-8")

    if diff_out is not None:
        diff_out.parent.mkdir(parents=True, exist_ok=True)
        new_lines = patched.splitlines(keepends=True)
        diff = "".join(
            difflib.unified_diff(
                [ln.rstrip("\r\n") + "\n" for ln in orig_lines],
                [ln.rstrip("\r\n") + "\n" for ln in new_lines],
                fromfile="a/analysis/stripmain.m",
                tofile="b/analysis/stripmain.m",
                n=3,
            )
        )
        diff_out.write_text(diff, encoding="utf-8", newline="\n")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="cmd", required=True)

    p_loc = sub.add_parser("patch-batch")
    p_loc.add_argument("--file", type=Path, required=True)
    p_loc.add_argument("--isolated-root", required=True)
    p_loc.add_argument("--diff-out", type=Path)

    p_obs = sub.add_parser("patch-observer")
    p_obs.add_argument("--file", type=Path, required=True)
    p_obs.add_argument("--diff-out", type=Path)

    args = parser.parse_args()
    if args.cmd == "patch-batch":
        root_posix = Path(args.isolated_root).as_posix().rstrip("/")
        patch_batchcufsm5_location(args.file, root_posix, args.diff_out)
    elif args.cmd == "patch-observer":
        patch_stripmain_observer(args.file, args.diff_out)
    return 0


if __name__ == "__main__":
    sys.exit(main())
