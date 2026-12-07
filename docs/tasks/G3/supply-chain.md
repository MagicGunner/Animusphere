# Animusphere G3 · 原生供应链、许可证、SBOM 与三平台准入核查

- **基点 SHA**：`alpha2-b-g = d8d649ef9ac256ab18e4cff994fe0268e0683a58`
- **适用范围**：仅限隔离源码原型（`experiments/G3/`），遵守 [ADR-0007](../../adr/ADR-0007-alpha.md)、[ADR-0009](../../adr/ADR-0009-delivery.md) 及 [B2 原生批准书](../B2/native.md)。
- **禁止项复核**：零 Python/SciPy/NumPy wheel DLL 复制、零 MATLAB/MKL、零 FLINT/pyCUFSM、零 `libgfortran`/`libgcc`/`libquadmath`/`libwinpthread`/`libgomp`、零 ReLAPACK、零生产项目/包锁修改。**无外发或产品接入许可。**

---

## 1. 锁定上游源码与许可证全文核对

本原型严格使用 B2 锁定的 OpenBLAS `v0.3.30` 源码归档（`24,699,801` 字节，PAX commit `993fad6aebbce34a97d3f8c34d6d79d35b64cc48`，包内 `LAPACK 3.12.0` + `C_LAPACK` + `LAPACKE`）：

| 归档路径 | 本地通知副本 | 字节数 | 实测 SHA-256 | 与 B2 `native.md` 核对 |
|---|---|---:|---|---|
| 完整 `OpenBLAS-0.3.30.tar.gz` | 外部构建缓存（不入库） | `24699801` | `27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d` | 一致 |
| `OpenBLAS-0.3.30/LICENSE` | [OpenBLAS-0.3.30-LICENSE.txt](notices/OpenBLAS-0.3.30-LICENSE.txt) | `1548` | `190b5a9c8d9723fe958ad33916bd7346d96fab3c5ea90832bb02d854f620fcff` | 一致 |
| `OpenBLAS-0.3.30/lapack-netlib/LICENSE` | [LAPACK-3.12.0-LICENSE.txt](notices/LAPACK-3.12.0-LICENSE.txt) | `2266` | `978539245c405775bf347b1256c36df4daf8b69a64b099e94b1d53742201621e` | 一致 |
| `OpenBLAS-0.3.30/lapack-netlib/LAPACKE/LICENSE` | [LAPACKE-LICENSE.txt](notices/LAPACKE-LICENSE.txt) | `1545` | `871f415ebd2fd06c7ab8cc3c0016aa2d26b918622345116e2d0c740b688d4843` | **注 1** |
| `OpenBLAS-0.3.30/reference/LICENSE` | [Reference-BLAS-LICENSE.txt](notices/Reference-BLAS-LICENSE.txt) | `963` | `c1ceeff23f242ddac805ba9d332f58b559454ec00447e65540c0e818f7de69da` | 一致 |
| `OpenBLAS-0.3.30/lapack-netlib/INSTALL/ilaver.f` | 上游树核验 | — | `23bd25e2d3dae59da0ae2913ab02c034cc3408433a04bdf6de263d5ed53ce00a` | 一致 |

> **注 1（B2 文档 1 字符勘误记录）**：`docs/tasks/B2/native.md` 第 20 行登记 `lapack-netlib/LAPACKE/LICENSE` 的 SHA-256 末段为 `...2d6c740b688d4843`，而锁定归档内 `tar.gz` 字节流与解包磁盘文件（均 `1545` 字节）的实际 SHA-256 末段为 `...2d0c740b688d4843`（`6` vs `0` 一位十六进制录入笔误；归档整体 SHA-256 及 PAX commit 与 B2 完全一致）。因 `docs/tasks/B2/` 只读，本文如实记录未改动 B2 文件。

### 许可证与法务义务结论
- **OpenBLAS v0.3.30 / Reference LAPACK 3.12.0 / LAPACKE**：均为 BSD 三条款（`BSD-3-Clause`），已于 [notices/](notices/) 逐字保留 OpenBLAS Project、University of Texas at Austin、University of Tennessee & Research Foundation、UC Berkeley、University of Colorado Denver 及 Intel Corp. 的版权、免责与非背书条款，**无产品源码公开义务**。
- **采用 `C_LAPACK=ON` + MSVC 纯 C 编译的供应链优势**：本机无 Fortran 编译器，且 OpenBLAS `v0.3.30` 锁定树内置完整 `lapack-netlib/SRC/*.c`（2,099 份与 MSVC `_MSC_VER` 兼容的 C 源码）。启用 `C_LAPACK=ON NOFORTRAN=1 BUILD_RELAPACK=OFF USE_THREAD=0 USE_OPENMP=0 INTERFACE64=0` 后，静态链接进 `animusphere_g3_abi_v1.dll` 并通过 `/OPT:REF` 裁剪，**完全消除了 `libgfortran`、`libgcc`、`libquadmath`、`libwinpthread`、`libgomp` 及任何 LGPL/GPL 运行库依赖**！

---

## 2. `win-x64` 实测 PE 闭包、链接映射与 SBOM

- **构建脚本**：[experiments/G3/native/build-win-x64.ps1](../../../experiments/G3/native/build-win-x64.ps1)
- **工具链**：Visual Studio Community 2026 `18.12.1`（MSVC `19.52.37029.0`, Hostx64/x64）、CMake `4.3.1-msvc1`、Ninja `1.13.2`
- **关键编译与链接选项**：
  - OpenBLAS：`/fp:precise /GL-`，`BUILD_SHARED_LIBS=OFF`、`C_LAPACK=ON`、`NOFORTRAN=1`、`TARGET=GENERIC`、`DYNAMIC_ARCH=OFF`、`USE_THREAD=0`、`USE_OPENMP=0`、`NUM_THREADS=1`、`INTERFACE64=0`、`BUILD_RELAPACK=OFF`、`BUILD_DOUBLE=ON`、`BUILD_SINGLE/COMPLEX/COMPLEX16=OFF`
  - Shim DLL：`/O2 /Ob2 /DNDEBUG /fp:precise /GL- /W4 /WX -MD`，`/DEF:as_g3_abi_v1.def`，`/OPT:REF /OPT:ICF /DYNAMICBASE /NXCOMPAT /HIGHENTROPYVA /MAP`
- **产物摘要**：
  - 文件：`animusphere_g3_abi_v1.dll`（`450,560` 字节，构建于仓库外临时目录）
  - SHA-256：`3ae9916fbc5a97f6402967d11adb40b02a601e2051b41420ccdcfab676b44115`
  - PE 架构：`8664 machine (x64)`，DLL 特性 `0x160`（`HIGHENTROPYVA | DYNAMICBASE | NXCOMPAT`）
  - 代码签名：`NotSigned`（本地可追溯自建隔离原型，**禁止对外分发**）
  - 导出表（`dumpbin /EXPORTS`）：**严格仅 3 个 C 符号** `as_g3_abi_v1`、`as_g3_query_v1`、`as_g3_run_v1`（0 私有符号泄漏）
  - 动态依赖闭包（`dumpbin /DEPENDENTS`）：仅 8 个系统/MSVC 运行库模块：
    - `KERNEL32.dll`
    - `VCRUNTIME140.dll`（宿主系统动态 CRT，不随原型私自捆绑）
    - `api-ms-win-crt-heap-l1-1-0.dll`、`api-ms-win-crt-math-l1-1-0.dll`、`api-ms-win-crt-stdio-l1-1-0.dll`、`api-ms-win-crt-string-l1-1-0.dll`、`api-ms-win-crt-convert-l1-1-0.dll`、`api-ms-win-crt-runtime-l1-1-0.dll`
  - 链接映射逐对象审计（`animusphere_g3_abi_v1.map`）：共 `274` 个对象（`248` 个 OpenBLAS/LAPACK/LAPACKE 双精度对象 + `1` 个 `as_g3_abi_v1.c.obj` + `25` 个 MSVC CRT 胶水对象），**0 命中**禁用组件（`relapack`/`gfortran`/`quadmath`/`libgcc`/`winpthread`/`gomp`/`scipy`/`numpy`/`mkl`/`flint`/`f2c`）。
- **SBOM 与完整清单**：
  - CycloneDX 1.5：[sbom-win-x64.cdx.json](sbom-win-x64.cdx.json)
  - SPDX 2.3：[sbom-win-x64.spdx.json](sbom-win-x64.spdx.json)
  - 3-RID 供应链总清单（含全部 248 个链接对象名）：[supply-chain-manifest.json](supply-chain-manifest.json)

---

## 3. 三平台（3 RID）供应链与装载状态矩阵

| RID | 原生构建脚本 | 静态与运行核查状态 | 装载策略 / 限制 | 阻塞原因与后续要求 |
|---|---|---|---|---|
| `win-x64` | [build-win-x64.ps1](../../../experiments/G3/native/build-win-x64.ps1) | **本地原型通过**（PE/导出/依赖/映射/SBOM/离线装载/防 PATH 抢占全通过；未签名，禁外发） | 绝对路径 + `native-manifest.json` SHA-256 预检 + `LoadLibraryExW(LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR \| LOAD_LIBRARY_SEARCH_SYSTEM32)` + `GetModuleFileNameW` 回核 | 生产分发仍需代码签名、干净机器复核与 N2/B/总控签署 |
| `linux-x64` | [build-linux-x64.sh](../../../experiments/G3/native/build-linux-x64.sh) | **Blocked / NotRun** | 预设 `-Wl,--version-script=as_g3_abi_v1.ld`、`INSTALL_RPATH=$ORIGIN`、`C_LAPACK=ON`、`readelf -h/-d/-V` 与 `nm -D` 核查脚本就绪 | 本机无 Linux x64 主机且未安装 WSL 发行版；按 B2 规则不自动安装工具链，待实机或受控 CI 复核 |
| `osx-arm64` | [build-osx-arm64.sh](../../../experiments/G3/native/build-osx-arm64.sh) | **Blocked / NotRun** | 预设 `-Wl,-exported_symbols_list,as_g3_abi_v1.exp`、`@loader_path`、`C_LAPACK=ON`、`otool -L/-l` 与 `codesign -dvv` 核查脚本就绪；**禁用 Apple Accelerate 静默替代** | 本机无 macOS ARM64 实机；待实机自建、签名/公证与复核 |
