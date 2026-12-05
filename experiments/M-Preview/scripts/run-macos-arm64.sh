#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
PREVIEW_DIR="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${PREVIEW_DIR}/../.." && pwd)"
BENCH_OUT="${REPO_ROOT}/docs/tasks/M-Preview/benchmarks"
SHOT_OUT="${REPO_ROOT}/docs/tasks/M-Preview/screenshots/macos-arm64"

echo "[M-Preview macOS Verify] Host: $(uname -a)"
echo "[M-Preview macOS Verify] .NET SDK: $(dotnet --version)"

cd "${PREVIEW_DIR}"
dotnet restore Animusphere.ModePreview3D.slnx --locked-mode
dotnet test Animusphere.ModePreview3D.slnx -c Release --no-restore

dotnet run --project src/Animusphere.ModePreview3D.App -c Release --no-build -- \
  --benchmark --out "${BENCH_OUT}" --frames 40

dotnet run --project src/Animusphere.ModePreview3D.App -c Release --no-build -- \
  --ui-verify --out "${BENCH_OUT}" --screenshots "${SHOT_OUT}"

echo "[M-Preview macOS Verify] Done. Reports in ${BENCH_OUT}, screenshots in ${SHOT_OUT}."
