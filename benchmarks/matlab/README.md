# Animusphere · Task C MATLAB 基准导出工具

本目录包含面向已授权 MATLAB 环境的**可重跑、全隔离**基准导出脚本与补丁工具，用于在绝不修改只读原始参考仓库 `CUFSM_ROOT`（锁定提交 `ab449cef8d05bb489df591d2e5b4e74571a793f5`）的前提下，生成候选数据以核对冻结基准 `benchmarks/fixtures/`。

## 目录内容

- `run_export.ps1`：一键重跑入口。前置与后置均核验 `CUFSM_ROOT` 的提交、只读干净状态及 `reference/manifests/audit.py`，在系统临时目录（严格位于本仓库与 `CUFSM_ROOT` 之外）通过 `git archive` 生成两份独立隔离副本（`orig_copy` 与 `obs_copy`）。
- `apply_observer_patch.py`：仅对隔离副本应用可审计的最小补丁，并导出统一 diff 到工作目录的 patches 子目录，已归档版本见 `benchmarks/matlab/patches/`：
  - `patches/batchcufsm5_location_only.patch`：仅替换 `examples/batchcufsm5.m` 第 24 行硬编码作者路径。
  - `patches/stripmain_observer.patch`：仅向 `obs_copy/analysis/stripmain.m` 插入只读观测钩子，不改变任何数值运算、矩阵或随机数状态。
- `capture_orig_env.m`：在干净 `-batch` 会话运行完 `batchcufsm5.m` 后立即抓取脱敏搜索路径、`which -all`、MATLAB 版本、工具箱列表、线程数及默认 RNG 状态（严禁输出任何许可密钥或机器私有目录）。
- `export_benchmarks.m`：执行观测副本复现、原版与观测副本一致性校验、标量与向量路径对照、SI 单位等价检验（含平动与转角量纲缩放核对）、派生小基准（多边界多项耦合、纯弯不定 `Kg` 对照 QZ 全谱、矩形闭口截面）以及 A-01 非对称截面核查。
- `finalize_manifest.py`：汇总全部环境元数据、解析函数 SHA-256、补丁哈希与所有导出基准文件 SHA-256，写出输出目录下的 manifest.json。

## 重跑命令（需授权 MATLAB 与 Python 3.10+）

```powershell
pwsh -NoProfile -File benchmarks/matlab/run_export.ps1 -CufsmRoot "D:\00-Code\cufsm-git"
```

可选参数：
- `-MatlabExe`：显式指定 `matlab.exe` 路径（默认使用 `PATH` 中的 `matlab`）。
- `-OutputDir` 指定新建的仓库外输出目录，默认在临时目录生成唯一名称。工作目录也必须全新，二者父目录须已存在。仅 C 经独立审核后更新冻结数据。
- `-WorkDir`：指定仓库外的临时隔离目录（默认 `%TEMP%\animusphere-cufsm-isolated-<timestamp>`）。
- `-KeepWorkDir`：保留临时隔离副本用于人工抽检。

## 二进制格式约定

所有 `.bin` 矩阵与振型文件均采用：
- 数据类型：IEEE-754 `float64`（双精度）
- 字节序：小端（`little-endian`）
- 存储顺序：列主序（`column-major`，与 MATLAB 内存布局一致）
- 自由度顺序（每纵向项 `4n`）：`[U_1, V_1, ..., U_n, V_n, W_1, R_1, ..., W_n, R_n]`

## 许可与边界说明

- 本目录不含任何上游 CUFSM `.m` 源码复制或 `.mat` 二进制资产。
- CI 与下游 C# 测试只读取冻结的 `benchmarks/fixtures/`，运行测试不需要安装 MATLAB。
