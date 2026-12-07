#!/usr/bin/env bash
# Reproducible build script for Animusphere G3 native C ABI v1 shim on osx-arm64.
# Requires Apple Clang + CMake + Ninja on a real macOS ARM64 host (uses C_LAPACK=ON; does NOT substitute Accelerate).
set -euo pipefail

if [[ $# -lt 1 ]]; then
  echo "Usage: $0 <work_dir> [tarball_path]" >&2
  exit 2
fi

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WORK_DIR="$1"
TARBALL="${2:-$WORK_DIR/OpenBLAS-0.3.30.tar.gz}"
EXPECTED_SHA="27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d"

mkdir -p "$WORK_DIR/src" "$WORK_DIR/logs" "$WORK_DIR/native-out/osx-arm64"

if [[ ! -f "$TARBALL" ]]; then
  echo "Missing locked OpenBLAS v0.3.30 archive at $TARBALL" >&2
  exit 1
fi

ACTUAL_SHA="$(shasum -a 256 "$TARBALL" | awk '{print $1}')"
if [[ "$ACTUAL_SHA" != "$EXPECTED_SHA" ]]; then
  echo "SHA-256 mismatch: expected $EXPECTED_SHA, got $ACTUAL_SHA" >&2
  exit 1
fi

if [[ ! -f "$WORK_DIR/src/OpenBLAS-0.3.30/CMakeLists.txt" ]]; then
  tar -xzf "$TARBALL" -C "$WORK_DIR/src"
fi

OB_SRC="$WORK_DIR/src/OpenBLAS-0.3.30"
OB_BLD="$WORK_DIR/openblas-osx-arm64"
OB_INST="$WORK_DIR/install-osx-arm64"
SHIM_BLD="$WORK_DIR/shim-osx-arm64"

cmake -G Ninja -S "$OB_SRC" -B "$OB_BLD" \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_OSX_ARCHITECTURES=arm64 \
  -DCMAKE_OSX_DEPLOYMENT_TARGET=13.0 \
  -DCMAKE_INSTALL_PREFIX="$OB_INST" \
  -DCMAKE_C_FLAGS="-fno-fast-math -fPIC" \
  -DBUILD_SHARED_LIBS=OFF \
  -DC_LAPACK=ON \
  -DNOFORTRAN=1 \
  -DTARGET=ARMV8 \
  -DDYNAMIC_ARCH=OFF \
  -DUSE_THREAD=0 \
  -DUSE_OPENMP=0 \
  -DNUM_THREADS=1 \
  -DINTERFACE64=0 \
  -DBUILD_RELAPACK=OFF \
  -DBUILD_WITHOUT_LAPACK=OFF \
  -DBUILD_WITHOUT_LAPACKE=OFF \
  -DBUILD_TESTING=OFF \
  -DBUILD_BENCHMARKS=OFF \
  -DBUILD_SINGLE=OFF \
  -DBUILD_DOUBLE=ON \
  -DBUILD_COMPLEX=OFF \
  -DBUILD_COMPLEX16=OFF 2>&1 | tee "$WORK_DIR/logs/openblas-configure-osx-arm64.log"

cmake --build "$OB_BLD" --target openblas_static -j "$(sysctl -n hw.ncpu)" 2>&1 | tee "$WORK_DIR/logs/openblas-build-osx-arm64.log"
cmake --install "$OB_BLD" --prefix "$OB_INST"

cmake -G Ninja -S "$SCRIPT_DIR" -B "$SHIM_BLD" \
  -DCMAKE_BUILD_TYPE=Release \
  -DCMAKE_OSX_ARCHITECTURES=arm64 \
  -DCMAKE_OSX_DEPLOYMENT_TARGET=13.0 \
  -DOPENBLAS_INSTALL_DIR="$OB_INST" \
  -DAS_G3_BUILD_FAULT_FIXTURE=ON 2>&1 | tee "$WORK_DIR/logs/shim-configure-osx-arm64.log"

cmake --build "$SHIM_BLD" -j "$(sysctl -n hw.ncpu)" 2>&1 | tee "$WORK_DIR/logs/shim-build-osx-arm64.log"

DYLIB_DST="$WORK_DIR/native-out/osx-arm64/libanimusphere_g3_abi_v1.dylib"
cp -f "$SHIM_BLD/libanimusphere_g3_abi_v1.dylib" "$DYLIB_DST"
cp -f "$SHIM_BLD/animusphere_g3_abi_v1.map" "$WORK_DIR/logs/animusphere_g3_abi_v1-osx-arm64.map"

{
  lipo -info "$DYLIB_DST"
  otool -L "$DYLIB_DST"
  otool -l "$DYLIB_DST"
  nm -gU "$DYLIB_DST"
  codesign -dvv "$DYLIB_DST" 2>&1 || true
} > "$WORK_DIR/logs/otool-osx-arm64.txt"

DYLIB_SHA="$(shasum -a 256 "$DYLIB_DST" | awk '{print $1}')"
DYLIB_BYTES="$(stat -f %z "$DYLIB_DST")"
cat > "$WORK_DIR/native-out/osx-arm64/native-manifest.json" <<EOF
{
  "schemaVersion": "1.0.0",
  "rid": "osx-arm64",
  "abiVersion": "0x00010000",
  "libraryFileName": "libanimusphere_g3_abi_v1.dylib",
  "sha256": "$DYLIB_SHA",
  "byteLength": $DYLIB_BYTES,
  "architecture": "arm64",
  "integerWidth": "LP64",
  "threading": "SingleThreadSequential",
  "openBlasVersion": "0.3.30",
  "openBlasTarballSha256": "$EXPECTED_SHA",
  "lapackVersion": "3.12.0"
}
EOF
echo "Built osx-arm64 native shim: $DYLIB_DST ($DYLIB_BYTES bytes, SHA-256: $DYLIB_SHA)"
