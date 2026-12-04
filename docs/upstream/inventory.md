# 上游快照及许可边界

[官方固定提交](https://github.com/thinwalled/cufsm-git/tree/ab449cef8d05bb489df591d2e5b4e74571a793f5)为 ab449cef8d05bb489df591d2e5b4e74571a793f5，树 9c786d418b4cd577215898c043a4c9737062db7b，本地描述 v5.70-13-gab449ce。Citation.cff 第 6–7 行标注 5.66 和发行 DOI，引用作者时另列实际提交，不将该 DOI 当成本快照标识。

## 换机复核

从官方仓库单独检出该提交。保留完整 MATLAB 原件在仓库外，不同步资产或改写源码。在任务工作树中用 Python 3.10+、Git 运行以下命令。CUFSM_ROOT 指向只读参考目录。

```powershell
python reference/manifests/audit.py "$env:CUFSM_ROOT"
```

macOS/Linux 将参数改为 "$CUFSM_ROOT"。默认只比较已有清单，非零退出须查明差异。仅维护者更新时加 --write。脚本逐个读取锁定的 Git blob，校验 Git 对象、SHA-256 和工作副本，允许文本 LF/CRLF 差异。未跟踪文件不进入清单，也不得进入基准搜索路径。

- [快照](../../reference/manifests/snapshot.tsv) 438 行，含 Git 路径、字节数、blob、原始字节 SHA-256、许可分组。Windows 检出 175 个逐字节相同，263 个仅换行不同。清单 SHA-256 为 29c4ac57b870e18c8b704802b8195763fdabc1a5393778b0af47ea88f908ab55。
- [函数索引](../../reference/manifests/functions.tsv) 覆盖 251 个 .m，包括 279 条具名声明和 59 个没有匹配声明的文件。行号 0 表示无声明。按文本识别，可能包含局部函数，不代表运行时调用。
- [同名文件](../../reference/manifests/duplicates.tsv) 忽略大小写后 6 组共 23 个路径。shapef 两份相同，cutwp_prop2、doubler、stresgen、yieldMP 各有两种内容，13 个 modelData 分属不同例。另有文件名与首个函数名不同，重点核查 Ymprime_at_ys 和 dispshp2_fine。禁止用递归添加全部路径选择实现。

## 许可处置

| 清单标记 | 证据与处置 |
|---|---|
| preserve | [根 MIT 许可](../../reference/licenses/CUFSM-MIT.txt)第 1–21 行，Copyright (c) 2023 Benjamin W. Schafer。复制或移植实质部分时保留完整版权、许可与免责文本，随分发包提供第三方声明。 |
| root-mit-review | 其余 MATLAB 源文件处于根许可覆盖候选范围。扫描版权、许可、File Exchange 和来源提示。保留原作者与修改说明，逐个核查实际移植函数及其依赖，不据根许可一概放行。 |
| individual-notice-hold | helpers/findjobj.m 第 115–123 行有 Yair M. Altman 的独立署名条件和 File Exchange 来源。interface/boundcond.m 第 251 行引用被注释。首版不移植或分发该 GUI 工具。 |
| guide-hold | examples/2006_dsm_design_guide 下有设计指南 PDF、ZIP、脚本与数据。未确认附件及内嵌资源权利，禁止整目录复制或转发。 |
| asset-hold | 其他数据和资源含 .mat、图像、界面、备份和元数据。只保留清单。逐件查清来源与分发条件后再考虑引入。 |

本次只提交清单、原创审计说明和检查脚本。没有复制 MATLAB 代码、论文、示例二进制或图标。外部 MATLAB/工具箱许可、原始文件和导出数据的再分发权限须单独审查。静态扫描不构成对全部文件的法律授权。
