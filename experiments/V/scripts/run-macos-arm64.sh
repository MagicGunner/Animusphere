#!/usr/bin/env bash
set -euo pipefail

# Animusphere · Task V macOS ARM64 Real-Machine Verification Script
# Usage: bash experiments/V/scripts/run-macos-arm64.sh

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
V_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
REPO_ROOT="$(cd "${V_ROOT}/../.." && pwd)"

BENCH_DIR="${REPO_ROOT}/docs/tasks/V/benchmarks"
SHOT_DIR="${REPO_ROOT}/docs/tasks/V/screenshots-osx-arm64"
ENV_LOG="${BENCH_DIR}/osx-arm64-environment.txt"

if [[ "$(uname -s)" != "Darwin" || "$(uname -m)" != "arm64" ]]; then
  echo "Blocked: macOS on native ARM64 is required." >&2
  exit 1
fi
cd "$V_ROOT"
if [[ "$(dotnet --info | awk '/RID:/ { print $2 }')" != "osx-arm64" ]]; then
  echo "Blocked: use a native osx-arm64 .NET SDK." >&2
  exit 1
fi

mkdir -p "${BENCH_DIR}" "${SHOT_DIR}"

echo "================================================================"
echo "Animusphere · Task V macOS ARM64 Verification"
echo "Repo Root : ${REPO_ROOT}"
echo "Proto Root: ${V_ROOT}"
echo "================================================================"

{
  echo "Timestamp UTC : $(date -u +"%Y-%m-%dT%H:%M:%SZ")"
  echo "uname -a      : $(uname -a)"
  echo "arch          : $(uname -m)"
  if command -v sw_vers >/dev/null 2>&1; then
    echo "--- sw_vers ---"
    sw_vers
  fi
  if command -v sysctl >/dev/null 2>&1; then
    echo "CPU Brand     : $(sysctl -n machdep.cpu.brand_string 2>/dev/null || true)"
    echo "Logical CPUs  : $(sysctl -n hw.logicalcpu 2>/dev/null || true)"
    echo "Memory Bytes  : $(sysctl -n hw.memsize 2>/dev/null || true)"
  fi
  if command -v system_profiler >/dev/null 2>&1; then
    echo "--- Displays ---"
    system_profiler SPDisplaysDataType 2>/dev/null || true
  fi
  echo "--- dotnet --version (inside experiments/V) ---"
  (cd "${V_ROOT}" && dotnet --version)
  echo "--- dotnet --info (head) ---"
  (cd "${V_ROOT}" && dotnet --info | sed -n '1,30p')
} | tee "${ENV_LOG}"



cd "${V_ROOT}"

echo ""
echo "[1/4] Restoring and building Release with pinned .NET 10 SDK..."
dotnet restore Animusphere.Visualization3D.Prototype.slnx --locked-mode
dotnet build Animusphere.Visualization3D.Prototype.slnx -c Release --no-restore

echo ""
echo "[2/4] Running deterministic xUnit rendering & occlusion test suite..."
dotnet test Animusphere.Visualization3D.Prototype.slnx -c Release --no-build

echo ""
echo "[3/4] Running CPU 3D rasterizer benchmark matrix (2k..200k tris, 720p..4K)..."
dotnet run --project src/Animusphere.Visualization3D.Prototype -c Release --no-build -- \
  --benchmark --out "${BENCH_DIR}" --frames 40

echo ""
echo "[4/4] Running live Avalonia Desktop UI verification (Retina DPI, 100x switch, PNG capture)..."
dotnet run --project src/Animusphere.Visualization3D.Prototype -c Release --no-build -- \
  --ui-verify --out "${BENCH_DIR}" --screenshots "${SHOT_DIR}"

echo ""
echo "================================================================"
echo "macOS ARM64 automated verification finished!"
echo "Generated outputs:"
echo "  - ${ENV_LOG}"
echo "  - ${BENCH_DIR}/osx-arm64-benchmark.json"
echo "  - ${BENCH_DIR}/osx-arm64-benchmark.csv"
echo "  - ${BENCH_DIR}/osx-arm64-ui-verification.json"
echo "  - ${SHOT_DIR}/manifest.tsv & *.png"
echo ""
echo "To launch the interactive GUI manually for trackpad/window feel inspection:"
echo "  cd \"${V_ROOT}\" && dotnet run --project src/Animusphere.Visualization3D.Prototype -c Release --no-build"
echo "================================================================"
