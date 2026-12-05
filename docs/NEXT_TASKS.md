# Animusphere 下一阶段任务

以下是任务分配，尚未执行。C、G、D、F 可同时启动，E 可用手工网格起步。推荐先保障 C 与 G 的独立工位。C 导出基准，N 独立复核。求解器、上游公式或公共契约有争议时提交差异与最小复现，由集成人审定。

从最新 origin/master 建分支。后续依赖尚未进入 master 时等待或使用集成人指定且含依赖的提交。以下指令仅在用户委派相应任务后执行。工具中无指定模型时，用同等级推理模型。路径为建议，已有工作树先检查并继续，不覆盖。

其余任务 H、I 可在确有桌面需要时并行。L 等 K 的普通解，M 等 H/I/K 和采样，O 等 N/M 及工程复核。V 的 Mac 实机补测使用新分支，保留历史 codex/v。未列入当前批次的项目不提前启动。

## C 官方基准

[任务书与修改白名单](agents/C.md) · 现在，A、C0、B 和授权 MATLAB。推荐 Codex + MATLAB Batch，`gpt-6.2-astra`，`high`。

```text
只执行 Animusphere C。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/C.md。核对 git fetch origin、工作树和前置成果。前提为现在，A、C0、B 和授权 MATLAB。在 D:\00-Code\Animusphere-c 使用独立分支 codex/c，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
在仓库外的隔离副本复现 batchcufsm5，保留脚本补丁、path、which -all、输入及函数哈希。输出可重跑导出脚本和冻结清单。先核实原单位、原例均匀轴压及加密网格，逐层导出属性、应力、矩阵、正根和振型，重跑比对。另建非对称截面派生例，对照两份 stresgen 的 M11、theta 和受压侧。冲突不得静默修正。仅提交获准分发的小型基准，缺授权只提交生成步骤。禁止把 pyCUFSM 或 C# 输出当作真值。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## G 广义特征值求解试验

[任务书与修改白名单](agents/G.md) · 现在，B。正式对标依赖 C。推荐 Codex + Rider/xUnit，`gpt-6.2-astra`，`xhigh`。

```text
只执行 Animusphere G。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/G.md。核对 git fetch origin、工作树和前置成果。前提为现在，B。正式对标依赖 C。在 D:\00-Code\Animusphere-g 使用独立分支 codex/g，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
在数值目录用构造矩阵验证 K 正定时的倒数谱路线与独立全谱参考，禁止求逆 Kg。交付试验、逐例残差、根数、近重根子空间、峰值内存及后端决策。覆盖拉压不定、奇异 Kg、非正定 K、复根、零根、无有效正根与截断漏根。独立 QZ 环境缺失记 Blocked，不自行引入新原生包。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## D 四类预设与网格

[任务书与修改白名单](agents/D.md) · 现在，B。图纸仅真实工程验收需要。推荐 Antigravity + Rider/xUnit，`gpt-6.2-sol`，`high`。

```text
只执行 Animusphere D。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/D.md。核对 git fetch origin、工作树和前置成果。前提为现在，B。图纸仅真实工程验收需要。在 D:\00-Code\Animusphere-d 使用独立分支 codex/d，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
生成四类参数化截面的有向中线与直段、角区分组。输出确定性网格、编号映射和测试。验 ST170 的 41 个厚度、外 R40 到中线偏置、网格加密、反向和乱序、接缝无重复、无断环或交叉。拒绝无效内外半径和零长条带。只做网格，不改模板契约、不实现编辑器。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## F 纵向展开与模态采样

[任务书与修改白名单](agents/F.md) · 现在，A、B。正式对标依赖 C。推荐 Codex + Rider/xUnit，`gpt-6.2-astra`，`high`。

```text
只执行 Animusphere F。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/F.md。核对 git fetch origin、工作树和前置成果。前提为现在，A、B。正式对标依赖 C。在 D:\00-Code\Animusphere-f 使用独立分支 codex/f，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
按源码实现三边界的纵向函数、五个积分及原始三分量采样。输出方法卡、实现和独立积分、端部与采样点测试。覆盖项号跳跃、C-C 差 2、S-C 差 1 耦合、固定端位置、纯 V、纯 R 和斜条带。不得把实长当半波长，不用 V 的合成变形作数值基准。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## E 截面属性与应力

[任务书与修改白名单](agents/E.md) · 可先用手工网格，D 网格和 C 数据到位再验收。推荐 Codex + Rider/xUnit，`gpt-6.2-astra`，`high`。

```text
只执行 Animusphere E。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/E.md。核对 git fetch origin、工作树和前置成果。前提为可先用手工网格，D 网格和 C 数据到位再验收。在 D:\00-Code\Animusphere-e 使用独立分支 codex/e，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
实现同网格中线属性、闭口不可用项和形心轴参考应力，交付方法卡、非对称弯曲和内力回算测试。覆盖 ST170 等主惯性矩、轴压和三档压弯。与 C 复核 A-01，未批准前保持主轴入口禁用。验证非有限或退化模型不可静默通过。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## N 独立比较器

[任务书与修改白名单](agents/N.md) · C 提供冻结小例后可与 J 并行，完整验收等 K、L、M。推荐 Codex + xUnit，独立于 C/G 作者，`gpt-6.2-astra`，`xhigh`。

```text
只执行 Animusphere N。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/N.md。核对 git fetch origin、工作树和前置成果。前提为C 提供冻结小例后可与 J 并行，完整验收等 K、L、M。在 D:\00-Code\Animusphere-n 使用独立分支 codex/n，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
先做独立比较器及负对照，验证错序、反号、漏根、错单位、成簇模态和未执行状态。不得修改 C 的预期值。后续按 06 验收 969 组及补测，逐例输出差异和证据。未接入求解器时仅验比较器，不记实际对标通过。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## J 单元矩阵与组装

[任务书与修改白名单](agents/J.md) · 待 B、C、E、F，允许与 G 的后期验证并行。推荐 Codex + Rider/xUnit，`gpt-6.2-astra`，`xhigh`。

```text
只执行 Animusphere J。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/J.md。核对 git fetch origin、工作树和前置成果。前提为待 B、C、E、F，允许与 G 的后期验证并行。在 D:\00-Code\Animusphere-j 使用独立分支 codex/j，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
按标量路径实现单元弹性和几何刚度、变换、组装及首版范围的约化。输出与 C 的逐块矩阵差异，验证单项及三端部多项、斜条带、节点置换和耦合。明确拒绝未支持的约束，不改变目标方程。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## K 普通 FSM 编排

[任务书与修改白名单](agents/K.md) · 待 D、E、F、G、J 通过，不能提前标记对标完成。推荐 Codex + Rider/xUnit，`gpt-6.2-astra`，`high`。

```text
只执行 Animusphere K。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/K.md。核对 git fetch origin、工作树和前置成果。前提为待 D、E、F、G、J 通过，不能提前标记对标完成。在 D:\00-Code\Animusphere-k 使用独立分支 codex/k，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。
连接正式单工况和曲线入口，恢复未放大振型，核对长度、网格、项集和证据 ID。交付原例分层对标与 S-S 两入口等价、缺根、取消测试。与 N 独立比较，按同模型有效根相对误差 ≤ 0.1% 判定。P2 分开加密圆角、直段和纵向项。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```

## V Mac 实机补验

[任务书与修改白名单](agents/V.md) · 有 Apple Silicon 实机后独立并行。推荐 Antigravity + 原生 macOS Terminal，`gpt-6.2-sol`，`high`。

```text
只执行 Animusphere V。先读 AGENTS.md、docs/PROJECT_STATUS.md、docs/adr/ADR-0004-integration.md、docs/agents/V.md。核对 git fetch origin、工作树和前置成果。前提为有 Apple Silicon 实机后独立并行。在 ~/Code/Animusphere-v-mac 使用独立分支 codex/v-mac，从含依赖的最新集成基点开始，已有同名目录或分支不得覆盖。本次用补验分支替代历史任务书中的分支名。
仅补做 V 的 Mac 实机验收。按 docs/tasks/V/macos-arm64-verification.md 用原生 SDK 运行脚本并人工核查 Retina、中文、触控板、拾取、切片、动画及 100 次切换。交付脱敏日志、截图、P95 和资源变化。区分窗口处理耗时与呈现时延，保留 Windows 证据。缺机维持 Blocked。
严格按任务书白名单写入。共享契约、包锁与 CI 的变更交集成人。提交命令、测试结果、适用范围和阻塞记录。仅作本地阶段提交，未经授权不推送、不合并，也不启动其他任务。
```
