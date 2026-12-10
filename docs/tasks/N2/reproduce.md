# N2 运行记录与复核入口

审查结论为 [Failed](README.md)。[强制用例表](cases.md)列出九缺口、七个不足、五个护栏、J 与两份 C-R。[执行清单](../../../benchmarks/reports/N2/cli-commands.json)记录开发者一键脚本的实际 dotnet/Python 参数及独立三组回归的实际参数和退出码。[归档索引](../../../benchmarks/reports/N2/archive.json)固定大证据位置、主清单 SHA 和关键日志 SHA。

## 实际环境与来源

Windows x64 10.0.26300，PowerShell 7.6.9，Git 2.51.2.windows.1，SDK 10.0.115，运行时 10.0.15。Visual Studio 2026 18.12.1，MSVC 19.52.37029.0，CMake 4.3 系、Ninja。G3 构建日志保留 CMake 的开发提示和上游配置警告，主方案及 G3 托管 Release 构建均为零警告、零错误。所有原型能力限制按 [B2 ABI](../B2/abi.md) 读取。

| 实物 | 信任来源与本轮 SHA-256 |
|---|---|
| OpenBLAS 0.3.30 源归档，24,699,801 B | B2 锁定归档，`27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d`。自建脚本另核 LAPACK 3.12.0 和许可证文件。 |
| 实跑主 DLL，450,560 B | B-N 中 G3 供应链清单，`3ae9916fbc5a97f6402967d11adb40b02a601e2051b41420ccdcfab676b44115`。LP64、顺序单线程、ABI 0x00010000。 |
| 实跑故障 DLL，11,776 B | 缓存夹具无独立固定摘要，从签发树源码和上游锁定归档干净重建，`60019c9e9f9d3c278426fe4d350c2b6bc78616e925d3b5e4edab655e7c0c1c42`。同次重建的主库亦有独立记录；实跑使用与签发清单逐字节一致的主库。 |
| Python 3.11.9 | Python Software Foundation 有效签名。base exe `5f7b89a612c9b8af1d6456cdfcd1dbe5ca630849e79aebced9bee9a6694952ec`，新 venv launcher `21bb438c0d4a6f1f164b9a646f6ee000340185e5871180aec06db8d3f07c0082`。 |
| Python 数值环境 | NumPy 2.4.6、SciPy 1.17.1、python-flint 0.9.0 / FLINT 3.6.0、psutil 7.2.2、threadpoolctl 3.8.0。按版本从官方 PyPI 查询锁定文件，逐个校验 wheel SHA 后 `--no-index` 离线安装。实际两个 BLAS 依赖另核 G2 的 libs.json，176 个 DLL/PYD 已逐文件留 SHA。 |
| 开发证据 | 独立回读 G3-R 209 文件、18,350,489 B，与签发 intake 的 `e0c17f02f0667076b19610d6e7f12dea44939e0e2e1fc6c3f09d56492ad189f5` 一致。G2 另核 1,037 文件、734,992,472 B。 |

两份实跑 DLL 分别检查 PE 导入、导出、大小和哈希；夹具还导入 Windows CRT environment API。完整导入项、Python 解释器/DLL 哈希、wheel 文件 URL 与哈希、独立环境位置见[前置实测](../../../benchmarks/reports/N2/preflight.json)。软件产品的再分发审定另属 B。

## 命令与输出

以下 PowerShell 变量可替换为新目录以复跑。原始 `$work` 为 `C:/Users/MissBlue/AppData/Local/Temp/Animusphere-N2-c13f5c76e8ac467c84c58fa367f42c88`。脚本、观察器模板均在 [N2 比较器目录](../../../tests/Animusphere.Cufsm.Tests/N2/)。原生和 wheel 准备由复现者在导入数值库或加载 DLL 前完成。Python 使用断言；运行时 G3-R 无需 Python。

```powershell
$repo='C:/Users/MissBlue/.codex/worktrees/animusphere-n2/Animusphere'
$work=Join-Path $env:TEMP ('Animusphere-N2-' + [guid]::NewGuid().ToString('N'))
$g2='D:/00-Code/Animusphere-Evidence/G2/8ce38ef'
$intake='C:/Users/MissBlue/Documents/ChatGPT/光伏支架全栈软件设计/Animusphere-G3-R-intake-0b531c4.json'
$cache=Join-Path $env:TEMP 'Animusphere-G3-build'
$native=Join-Path $cache 'native-out/win-x64'
$fault=Join-Path $work 'native/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll'
$py=Join-Path $work 'env/Scripts/python.exe'
$n2=Join-Path $repo 'tests/Animusphere.Cufsm.Tests/N2'
Set-Location $repo
git status --short --branch
git show -s --format='%H %P' HEAD
git rev-parse 'refs/tags/p3-b-n^{}'
git merge-base --is-ancestor d8f8ef602e5e1f96e194240f9c55e3b7224788e0 0b531c45e33d4340edb3570821decb69a8460b7f
New-Item -ItemType Directory $work
pwsh -NoProfile -File experiments/G3/native/build-win-x64.ps1 -WorkDir "$work/native" -TarballPath "$cache/OpenBLAS-0.3.30.tar.gz" -BuildFaultFixture *> "$work/native-build.log"
"native-build $LASTEXITCODE" | Set-Content "$work/native-build.exit"
pwsh -NoProfile -File "$n2/prepare-python.ps1" -Work $work
pwsh -NoProfile -File "$n2/preflight.ps1" -RepoRoot $repo -Work $work -Intake $intake *> "$work/preflight.log"
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
$env:PYTHONDONTWRITEBYTECODE='1'
pwsh -NoProfile -File "$n2/replay.ps1" -RepoRoot $repo -Work "$work/run" -NativeDir $native -FaultDll $fault -PythonExe $py -Archive $g2 *> "$work/reproduce.log"
pwsh -NoProfile -File "$n2/check-suites.ps1" -RepoRoot $repo -Work "$work/separate" -NativeDir $native -FaultDll $fault -Archive $g2 *> "$work/separate.log"
dotnet run --project experiments/CERT/JExporter/JExporter.csproj -c Release -- $repo "$work/j_inputs" *> "$work/j_export.log"
dotnet test Animusphere.slnx -c Release --no-build --filter 'FullyQualifiedName~Tests.J.|FullyQualifiedName~J01ForensicTests|FullyQualifiedName~A01RPrincipalAxis' --logger 'console;verbosity=detailed' *> "$work/layers.log"
pwsh -NoProfile -File "$n2/capture.ps1" -RepoRoot $repo -Work $work -NativeDir $native -Archive $g2 *> "$work/capture.log"
pwsh -NoProfile -File "$n2/capture.ps1" -RepoRoot $repo -Work $work -NativeDir $native -Archive $g2 -BasesOnly *> "$work/bases.log"
pwsh -NoProfile -File "$n2/capture.ps1" -RepoRoot $repo -Work $work -NativeDir $native -Archive $g2 -ResourcesOnly *> "$work/resources.log"
& $py -B "$n2/reference.py" $repo $work $g2 *> "$work/reference-final.log"
& $py -B "$n2/g2_roots.py" $repo $work $g2 *> "$work/g2-roots.log"
& $py -B "$n2/compare.py" $repo $work $g2 "$work/pairs.json" *> "$work/compare-final.log"
& $py -B "$n2/forensics.py" $repo $work $g2 "$work/witness.json" *> "$work/witness-final.log"
& $py -B "$n2/qz_control.py" $repo $work $g2 "$work/qz" *> "$work/qz.log"
```

`replay.ps1` 在全新工作目录调用受测提交原有 `experiments/G3-R/run_g3r_reproduce.ps1` 并透传当前 N2 的 RepoRoot。开发者脚本和 N2 观察器各自产生新的求解；观察器引用字节相同的原型 DLL 和 Core DLL，将默认 JSON 忽略的完整左右列另存 binary64。开发者取发布右列的舍入一致性和摘要通过，可由独立检查重现。

| 命令组 | 实际退出码 | 证据 |
|---|---:|---|
| Git 身份与祖先、原生构建、wheel 安装和最终前置核验 | 0 | `native/logs` 的构建记录在归档 `build-evidence/logs`，以及 `install.log`、`preflight.json`。初次沙箱内 Git 状态读取无效，切换到签发工作树的有效权限复查为干净。 |
| 原脚本，含 restore --locked-mode、Release build/test、G3 build/probe、verify-abi、verify-g3r、certify-all、audit_g3r.py | 0；九个 dotnet 调用及一个 Python 调用各 0 | `reproduce.log`、`run/commands.jsonl`、`run/developer/`。受测脚本的审计结果与独立全谱结论分开。 |
| 独立 Release、ABI、边界 | 0、0、0，逐项断言 0 | `separate/trx/n2.trx`、`separate/abi`、`separate/gaps`，含故障取消、崩溃恢复与九缺口。 |
| JExporter、59 项分层测试、匿名观察器构建和运行、对合基及资源模式 | 各 0 | `j_inputs/`、`layers.log`、`capture/`、`involution-bases.json`、`resources.json`。 |
| 最终独立参考、164 个补充 G2 输入的全谱根计算 | 0、0 | `reference-v2/` 23 份含双侧空间的新参考，其中 10 个来自 G2；`independent-g2-roots/` 164 份新根证据，加上前述 10 个和 5 个精确护栏覆盖 179 个 G2 输入。 |
| 最终独立比较 | **1** | `compare-final.log`、`pairs.json`。3 个强制输入未达到原有全谱门槛，原始退出码保留。交付版对应归档 final/pairs.json，全零 Kg 的未定义规范化残差在该版记录为 null。 |
| 独立高精度失败见证、原矩阵核、C-R、对合提升和两次缺口对齐 | 0 | `witness.json` 的断言验证可重现的失败及通过项。 |
| 独立 SciPy 齐次 QZ 对照 | 0 | `qz/` 192 组原始左右列、α/β 和 `summary.json`。以零退出表示完成观察。 |
| Linux 宿主探测 `wsl.exe --list --verbose` | 1 | `wsl.txt`。macOS ARM64 本轮无运行环境。 |

前置检查第一次将主库的 PE 依赖集合直接用于夹具，退出 1；核对从源构建夹具的 CRT environment 导入后复查退出 0。独立参考第一轮为大块精确多项式超出预期资源，定点停止 N2 自己的进程，原始退出码 −1；第二轮为单个 96 阶对称多重谱保守停止，退出 1。保留部分结果、两轮日志及退出文件；最终用区间正定分解、重根球包围和子空间复核该点。独立比较曾有六个区间端点重叠暂不能裁定，以精确有理端点及重数补证后均通过。辅助有理矩阵接口第一次使用的零矩阵属性不存在，退出 1；改为逐项精确验零后退出 0。以上中间结果不计入受测程序失败数。

## 大数据与文件校验

外部归档 `D:/00-Code/Animusphere-Evidence/N2/c615d53-win-x64-c13f5c76`；清单 `all-files.csv` 自身 SHA-256 为 `b8bcbb1fa7ff2ba48fd26e3227a9fcaf4ea0b49c1dcbe65411489274297084d7`。1,104 份清单载荷共 130,854,136 B，已在目标处逐项重读。实验早期生成的中间谱和失败日志亦在清单内。归档中的主、故障 DLL 供本地验真，无生产或分发许可。

```powershell
$root='D:/00-Code/Animusphere-Evidence/N2/c615d53-win-x64-c13f5c76'
$m=Join-Path $root 'all-files.csv'
if((Get-FileHash $m).Hash -ne 'b8bcbb1fa7ff2ba48fd26e3227a9fcaf4ea0b49c1dcbe65411489274297084d7'){throw 'manifest'}
foreach($entry in Import-Csv $m){
    $f=Join-Path $root $entry.path
    if((Get-Item $f).Length -ne [long]$entry.bytes -or (Get-FileHash $f).Hash -ne $entry.sha256){throw $entry.path}
}
```

`pairs.json` 与 `witness.json` 的 SHA-256 分别为 `126a47df89b9870b10402efdd2bebc68f618e46355f0a928a9877e3b68baeea6`、`128c4b1e975b56738af9c38bf85c62eea015c5a45b473c814946c937b0a3e006`。上述两项为外部归档的 Windows 原始字节摘要。Git 约定 LF；提交版 pairs.json 的 SHA-256 为 c68f74e5a958696e64e4da80f4b2083a6a91bd8d7c214e1a0d4caa68952f2312，witness.json 为 51c2a76f602d9d115499f90a066f238dfbaf6aabee3a9b8d1325bdaf111a86c2。比较器显式写 LF 并已从归档重放核对。逐条记录中 status 1、2、3 为原型的认证、正根不足及护栏拒绝；independentStatus 是 N2 裁定。counts 顺序为正、负、无穷、floor；fullR/fullL、prefixR/prefixL 给出最小孤立 MAC、最大簇主角（rad）、最小簇秩比；missUncertainClipped 分别为包围失败数、未决数、截断的精确端点字符串数。资源列为该次原型信封的子进程指标。

Git 交付文件按 `git diff --name-only p3-b-n..HEAD` 查询，提交按 `git log -1 --format=%H -- docs/tasks/N2` 定位。脚本位于 N2 测试白名单下，独立观察工程仅在仓库外临时构建。

### 本地交付文件

- `tests/Animusphere.Cufsm.Tests/N2/` 包含 `prepare-python.ps1`、`preflight.ps1`、`replay.ps1`、`check-suites.ps1`、`capture.ps1`、`capture.cs.in`、`reference.py`、`g2_roots.py`、`compare.py`、`forensics.py`、`qz_control.py`。
- `benchmarks/reports/N2/` 包含 `archive.json`、`cli-commands.json`、`pairs.json`、`preflight.json`、`qz-control.json`、`resources.json`、`witness.json`。
- `docs/tasks/N2/` 包含 `README.md`、`cases.md`、`reproduce.md`。

从外部归档读取全部数据复跑 compare.py 和 forensics.py，分别退出 1、0，生成的逐例表和见证与提交文件逐字节一致。另核验 26 个本地文档链接、7 个 JSON 文件和白名单 Git 差异。
