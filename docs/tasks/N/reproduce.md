# N · 复跑与文件清单

在 PowerShell 7、N 仓库根执行。先确认基点、工作树和本机依赖。使用已含 NumPy/SciPy 的 Python 3.11，或只在当前进程将 PYTHONPATH 指向已有库目录。未安装时外部比较 Blocked。下面的退出码对应 [本机报告](README.md)。每个入口检查 $LASTEXITCODE。出现非预期错误时停止该项，不沿用旧日志。

## N 与 C

```powershell
Set-Location D:/00-Code/Animusphere-n
git status -sb
git rev-parse HEAD
git worktree list
git diff --check e90179d HEAD
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build
$t = "tests/Animusphere.Cufsm.Tests"
$v = "$t/Verification"
$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '1'
$env:DOTNET_PROCESSOR_COUNT = '1'
python -B $v/test_compare.py
python -B $v/inventory.py
python -B $v/box_certificate.py benchmarks/reports/N/box-input.json
```

以上退出 0。离线证书不需要 MATLAB。以下使用全新、仓库外、普通本地目录。保留临时副本供复核，不将导出写回 fixtures。

```powershell
$p = Join-Path $env:TEMP ("Animusphere-N-" + [guid]::NewGuid())
New-Item -ItemType Directory $p -ErrorAction Stop
& ./benchmarks/matlab/run_export.ps1 -OutputDir "$p/export" -WorkDir "$p/copy" -KeepWorkDir
python -B $v/frozen.py "$p/export"
matlab -batch "restoredefaultpath; addpath(fullfile(pwd,'tests','Animusphere.Cufsm.Tests','N')); observe_box('$p')"
python -B $v/box_certificate.py "$p"
```

依次退出 0、1、0、0。frozen.py 无参数可离线复核，重新导出记 NotRun。退出 1 保留两项截簇失败。observe_box 使用隔离观察副本，按冻结输入分别请求 6 和 8 根，检查矩阵不变、R 为单位阵，保存临时 MAT。首次开发回算发现 N 对 Mzz、M22 的方向写反，已按 C 明示的负号修正并重跑全部 12 项。精确证书初试在正负两侧各找一远根，区间异号检验失败。最终由多项式提出候选并精确核对每个区间，不预设两根异号。

## G-R 固定提交的隔离实验

无 MATLAB 时也可使用新建的 $p 运行此节及非 MATLAB 补测。归档不含 .git。禁止在 G-R 工作树执行下列构建或复制适配器。正式复核等待总控提供独立集成 SHA。

```powershell
$gr = "9c20cb49e97e9210387e6caeba4857eb391c177e"
git archive -o "$p/g.tar" $gr
New-Item -ItemType Directory "$p/g" -ErrorAction Stop
Push-Location "$p/g"
tar -xf ../g.tar
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build
python -B $t/G/compare_qz.py > ../legacy.log
python -B $t/G/verify_refined.py --raw > ../raw.log
python -B $t/G/verify_refined.py --require-raw-stress > ../stress.log
$env:ANIMUSPHERE_GR_EXPORT = '1'
dotnet test $t -c Release --no-build --filter 'FullyQualifiedName~G.Refined' --logger 'console;verbosity=detailed' > ../obs.log
Remove-Item Env:ANIMUSPHERE_GR_EXPORT
foreach ($n in 64,192,384) {
    dotnet test $t -c Release --no-build --filter "FullyQualifiedName~G.ResourceTests.RefinedOrder$n" --logger 'console;verbosity=detailed' | Select-String 'RESOURCE n='
}
$env:ANIMUSPHERE_REQUIRE_G_SUCCESS = '1'
try {
    dotnet test $t -c Release --no-build --filter FullyQualifiedName~IntegrationP1.FrozenProbeTests.OfficialHalfWave
} finally {
    Remove-Item Env:ANIMUSPHERE_REQUIRE_G_SUCCESS
}
Pop-Location
python -B $v/backend.py "$p/obs.log"
```

归档、锁定还原、Release 构建、185 项测试均退出 0。旧 QZ 入口退出 0 表示已知失败复现。--raw 退出 0 仍输出压力失败，--require-raw-stress 退出 1。详细日志导出、3 个资源测试与 backend.py 均退出 0。P1 严格入口退出 1，仍调用 G1，4 通过、len_100 失败。本次旧入口与严格检查在加入适配器后按各自过滤器执行，不调用适配器。

## N 额外输入

```powershell
New-Item -Force -ItemType Directory "$p/g/$t/N"
Copy-Item "$t/N/Probe.cs.in" "$p/g/$t/N/Probe.cs"
Push-Location "$p/g"
dotnet build $t -c Release --no-restore
Pop-Location

python -B $v/extra.py "$p" --export
$env:N_PENCILS = "$p/inputs.jsonl"
Push-Location "$p/g"
dotnet test $t -c Release --no-build --filter 'FullyQualifiedName~N.Probe' --logger 'console;verbosity=detailed' > ../extra.log
Pop-Location
python -B $v/extra.py "$p"

python -B $v/extra.py "$p" --matlab --export
$env:N_PENCILS = "$p/observed.jsonl"
Push-Location "$p/g"
dotnet test $t -c Release --no-build --filter 'FullyQualifiedName~N.Probe' --logger 'console;verbosity=detailed' > ../observed.log
Pop-Location
python -B $v/extra.py "$p" --matlab
Remove-Item Env:N_PENCILS
```

适配器构建、两次导出与两次日志采集均退出 0。两次独立检查均退出 1，具体失败见报告。日志采集成功仅表示返回记录可读及预取消检查通过。大日志、MAT、JSONL 与构建产物不提交。高阶、病态、原坐标 QZ 的结果依赖平台与输入舍入，必须复算。

## 本地修改

| 白名单目录 | 文件 |
|---|---|
| tests/Animusphere.Cufsm.Tests/Verification | compare.py、test_compare.py、strip.py、frozen.py、backend.py、extra.py、box_certificate.py、inventory.py |
| tests/Animusphere.Cufsm.Tests/N | ManifestTests.cs、Probe.cs.in、observe_box.m |
| benchmarks/reports/N | frozen.txt、backend.txt、extra.txt、observed.txt、box-input.json、certificate.txt、grid.txt |
| docs/tasks/N | README.md、reproduce.md |

文本表中根误差为比值，位次从 1 开始，MAC_loss 为 1−MAC，angle 为弧度，短横线表示无该项数据。frozen.txt 中 prefixCheck 仅表示可用参考前缀及相应检查，refPos 为数值参考的正根数。纯弯闭口完整计数以原输入精确证书为准。backend.txt 的 rank 是全谱含负根的最差相对差位次。extra.txt 与 observed.txt 将求解状态和比较状态分开。box-input.json 为原始失败输入的稀疏文本，规范化非零条目 SHA-256 见 certificate.txt。
