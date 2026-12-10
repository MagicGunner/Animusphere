# 第二轮 N2 复核命令与证据索引

本页的变量给出实际运行目录。重放时替换 `$t` 为全新的空目录。首轮归档只读；本轮归档按 [archive.json](../../../../benchmarks/reports/N2/round-2/archive.json) 中的目录、字节数和 SHA-256 逐文件校验。正式复现的 `RepoRoot` 始终指向签发的 N2 工作树。

```powershell
$n='C:/Users/MissBlue/.codex/worktrees/animusphere-n2/Animusphere'
$fix='D:/00-Code/Animusphere-Worktrees/Animusphere-g3-r'
$t='C:/Users/MissBlue/AppData/Local/Temp/Animusphere-N2-R2-9874e19c65644eb1ae0c99302d751d63'
$old='D:/00-Code/Animusphere-Evidence/N2/c615d53-win-x64-c13f5c76'
$g2='D:/00-Code/Animusphere-Evidence/G2/8ce38ef'
$wh="$env:TEMP/Animusphere-N2-c13f5c76e8ac467c84c58fa367f42c88/wheels"
$tar="$env:TEMP/Animusphere-G3-build/OpenBLAS-0.3.30.tar.gz"
$snapshot='C:/Users/MissBlue/Documents/ChatGPT/光伏支架全栈软件设计/Animusphere-G3-R-intake-b4ecf61.json'
$b="$n/tests/Animusphere.Cufsm.Tests/N2"
$r="$b/round-2"
$py="$t/env/Scripts/python.exe"
$nd="$t/native/native-out/win-x64"
$fd="$t/native/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll"
$env:PYTHONDONTWRITEBYTECODE='1'
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
Set-Location $n
git status --short --branch
git worktree list --porcelain
git show -s --format='%H %P' HEAD HEAD^2
git rev-parse 'p3-b-n-r2^{commit}' 'p3-b-n^{commit}'
git diff --exit-code HEAD^2 HEAD -- experiments src .github
git -C $fix rev-parse HEAD
```

### 来源、构建及平台

独立 DLL 构建在收到签发树前已在本轮新建的临时目录完成。构建来源固定为受测提交，随后逐个核对签发树与导出源码的全部 native 文件。Native 与 Fault 都由同一次独立编译链接产生。归档中的 `bootstrap-native.ps1` 和 `bootstrap-offline.ps1` 保留了准备阶段实际执行的完整 PowerShell 命令与参数；两进程原始退出码均为 0。受测目录、首次 N2 归档和开发归档中的 DLL 未用于加载。工具、实际加载路径、依赖和锁定来源分别保存在 `tools.json`、`materials.json`、`versions.log`、`source-check.json`、`native-pe.log`、`fault-pe.log`、`native/logs` 与 `replay.log`。

| 实物 | 版本或用途 | 已核 SHA-256 |
|---|---|---|
| OpenBLAS 上游源码包 | 0.3.30，静态单线程，LP64，LAPACK 3.12.0 | `27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d` |
| 新 Native DLL | win-x64，450,560 B，ABI 0x00010000，严格 manifest 通过 | `8bfa4a9c251a5a1eb54d4fc31b49a508ed8e5196e7be0ede2f69009cd377daba` |
| 新 Fault DLL | win-x64，11,776 B，故障加载专用 | `3174d114ec128b45deaf4880c01235eefc90b1a201e15fac6d313cee029baebc` |
| G3 Release 程序集 | 正式命令与独立观察器引用的同一实物 | `bf915ebe1c9dd90f93684f47ad2d4f1875e8a2f4217c1d4b19daef182efeb35c` |
| 基础解释器 / 隔离环境启动器 | CPython 3.11.9 x64，基础解释器 PSF 签名有效 | `5f7b89a612c9b8af1d6456cdfcd1dbe5ca630849e79aebced9bee9a6694952ec` / `21bb438c0d4a6f1f164b9a646f6ee000340185e5871180aec06db8d3f07c0082` |
| Python 运行库 | python311.dll | `0817a2a657a24c0d5fbb60df56960f42fc66b3039d522ec952dab83e2d869364` |

SDK 10.0.115，MSVC 19.52.37029.0，CMake 4.3.1-msvc1，Ninja 1.13.2。两个 DLL 的三个 C ABI 导出、PE 系统依赖、实际字节数及 SHA 单独核对。离线五个 wheel 逐一对照首轮已登记的 PyPI 下载 URL 和 SHA。安装后 176 个 .pyd/.dll 全量匹配独立清单，`pip check` 退出 0。FLINT 3.6.0 提供精确与球算术；NumPy/SciPy 的 BLAS 路径、版本和线程数保存在 `versions.log`。

```powershell
git -C $fix archive --format=tar --output="$t/source.tar" b4ecf61192b071c847106e5798c4dfd0948f48c8
New-Item -ItemType Directory "$t/source"
tar -xf "$t/source.tar" -C "$t/source"
Get-FileHash $tar
pwsh -NoProfile -File "$t/source/experiments/G3/native/build-win-x64.ps1" -WorkDir "$t/native" -TarballPath $tar -BuildFaultFixture
& C:/Python/3.11/python.exe -I -m venv "$t/env"
& $py -I -m pip --isolated install --no-index --find-links $wh numpy==2.4.6 scipy==1.17.1 python-flint==0.9.0 psutil==7.2.2 threadpoolctl==3.8.0
& $py -I -m pip check
Copy-Item -Recurse "$old/reference-v2","$old/independent-g2-roots" $t
& $py -B "$r/sources.py" $n $t $g2 $old $fix $snapshot $wh
```

`sources.py` 同时复核 71 个冻结项、20 个 C-R 项、1,037 个 G2 归档项、首轮 1,104 个文件及实际复用的 187 份独立参考。开发快照本身 SHA-256 为 `07cd2e35573d8f524c12ec39dcb995123d89947f540dee104fbe4646d18be238`。21 个交付文件在开发检出的原字节全部匹配；签发检出与 Git blob 则按规范化文本逐字节匹配。探索时直接以开发清单对签发树 LF 原字节比较曾退出 1，双层校验结果与各文件原始摘要保存在 `source-check.json`。此差异来自行尾表示。Windows 的独立 DLL 哈希与开发交付不同，两套证据按各自实际加载实物登记。

### 执行与原始退出码

这些入口展开的实际参数、顺序与子命令退出码在 `run/commands.jsonl`、`separate/commands.jsonl` 和 `independent.jsonl`。归档的 `*.exit` 为对应运行实收的退出码；脚本中用于拒绝超限的求解状态与命令进程退出码分别记录。

```powershell
& "$b/replay.ps1" -Work "$t/run" -RepoRoot $n -NativeDir $nd -FaultDll $fd -PythonExe $py -Archive $g2
dotnet run -c Release --project experiments/CERT/JExporter -- $n "$t/j_inputs"
pwsh -NoProfile -File "$r/verify.ps1" -RepoRoot $n -Work $t -NativeDir $nd -FaultDll $fd -Archive $g2 -PythonExe $py
pwsh -NoProfile -File "$r/probes.ps1" -RepoRoot $n -Work $t -NativeDir $nd -Archive $g2 -FaultDll $fd
& $py -B "$r/witness.py" $n $t $g2
pwsh -NoProfile -File "$r/layers.ps1" -RepoRoot $n -Work $t -PythonExe $py -Archive $g2
& $py -B "$b/qz_control.py" $n $t $g2 "$t/qz"
& $py -B "$r/endpoints.py" $n $t $g2
Copy-Item "$t/endpoints.json" "$t/endpoints-initial.json"
& $py -B "$r/refine.py" $n $t $g2
& $py -B "$r/endpoints.py" $n $t $g2
& $py -B "$r/decision.py" $t
wsl.exe --list --quiet
```

| 执行内容 | 原始退出码 | 原始证据 |
|---|---:|---|
| Native/Fault 独立构建，两 DLL 的 dumpbin；离线安装与环境核验 | 0 | `native.exit`、`native/logs`、两个 `*-pe.log`、`environment.log`、`install.log`、`sources.log` |
| 受测复现 `run_g3r_reproduce.ps1`，含锁定还原、Release 构建/292 项测试、G3 构建及 probe、33 ABI、16 边界及九缺口、全批和开发审计 | 全部 0 | `replay.log`、`run/commands.jsonl`、`run/developer` |
| 第二次独立进程执行 292/33/16；核验实际 TRX 与唯一测试 ID | 全部 0 | `separate/commands.jsonl`、`separate/trx/n2.trx`、`separate/abi`、`separate/gaps` |
| JExporter、192 对匿名捕获、对合基、闭口资源单测及独立比较 | 全部 0 | `j_inputs`、`capture`、`involution-bases.json`、`resources.json`、`pairs.json`、`independent.jsonl` |
| 原矩阵最终列、全簇、精确核、J/C-R 分层、定向 59/59、QZ 对照 | 全部 0 | `target-witness.json`、`full-clusters.json`、`layer-witness.json`、`layer-trx`、`qz` |
| 首次严格有理包围、九对高精度精化、最终匹配 | 1 / 0 / 0 | `endpoints-initial.*`、`refine.log`、`refined-endpoints`、`endpoints.json` |
| 资源探针构建、实测、44,164 个 .NET 精确分数往返 | 0 / 0 | `budget-build.log`、`budget-first.json`、`budget.json`。首版观测后新增了独立 5 s 慢调用对照；最终统计使用 `budget.json` |
| 独立最终判定器 | **1** | `decision.json`、`decision.log`、`decision.exit` |
| Linux 本机 WSL 宿主探测 | 1 | `wsl.log`、`wsl.exit`；Linux 算例未运行。macOS ARM64 本机无运行环境 |

最终严格有理端点规范流 SHA-256 为 `71350004a2c85c470a5dda57a802bd30c8f3528ce03582373439b8b9c6ae0298`。归档包含新运行的每对原始信封、最终左右列二进制、全簇明细、精确参考、工具日志与文件清单。原对复原方式为 G2 的已锁定 MAT、C-R 的列主序文件、JExporter 本次导出原始字节；各自的 SHA 在逐对记录中。[独立判定](README.md)

归档的 `review-code` 保存生成证据时的观察器。Git 文本规范化及两个 PowerShell 入口的末尾空行整理不影响执行内容；原始文件 SHA 以归档清单为准。
