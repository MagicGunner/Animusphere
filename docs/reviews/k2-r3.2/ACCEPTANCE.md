# K2-R3.2 Windows x64 阶段接受记录

2026-12-09，P3 正式接受 **K2-R3.2 Long Wavelength Verification 4a6cf2e** 作为 Windows x64 限定内部试用版。最终发布目录实测 7/7 通过；以 [窗口验收报告](D:/00-Code/Animusphere-Evidence/K2-R3.2/INTEGRATION-4a6cf2e-win-x64/WINDOW-RUN-2026-12-09/WINDOW-ACCEPTANCE.md) 和 [窗口 SHA-256 清单](D:/00-Code/Animusphere-Evidence/K2-R3.2/INTEGRATION-4a6cf2e-win-x64/WINDOW-RUN-2026-12-09/SHA256SUMS) 补全候选报告的窗口待验项。

| 项目 | 固定值 |
| --- | --- |
| 已接受的集成 SHA 和发布受测源码 | `4a6cf2e296afe11a071c18e263d6305663526608` |
| 集成分支 / 本地发布标签 | `codex/k2-r32-integration` / `k2-r3.2-win-x64` |
| Core/UI 合入 | `60b8ee0891e9f1224e30e25bdd7adba23e395f6a` |
| EXE SHA-256 | `6cc96ac183071359acd50b730a06a4bc544abc4279d7fad8a885066cb986e08a` |
| ZIP SHA-256 | `6a88a5b157e8c8fe06c99cce2e0cfb5932249869dda1aa1ac3cbcd5cb86af15b` |
| 373 个发布文件清单的 SHA-256 | `10e1e98055319819ffabc78d0d6f00bd080c306d57462699514a483e3d5a5eba` |
| 原有候选证据清单 SHA-256 | `49ddbfc45d57e508c1673ef3523979d03a189ba030c88dbff7efe1c2537459e6` |
| 窗口证据清单 SHA-256（23 个文件） | `b73690266d218c136a0616f219221f38996403ae8c44ea23b73c56e5e77ac2fa` |

从 [Windows x64 ZIP](D:/00-Code/Animusphere-Evidence/releases/K2-R3.2-4a6cf2e-win-x64.zip) 解压后运行 [Editor.cmd](D:/00-Code/Animusphere-Evidence/releases/K2-R3.2-4a6cf2e-win-x64/Editor.cmd) 或 [EXE](D:/00-Code/Animusphere-Evidence/releases/K2-R3.2-4a6cf2e-win-x64/Editor/Animusphere.Desktop.exe)。 [启动说明](D:/00-Code/Animusphere-Evidence/releases/K2-R3.2-4a6cf2e-win-x64/R32-START.md) · [候选集成报告](D:/00-Code/Animusphere-Evidence/K2-R3.2/INTEGRATION-4a6cf2e-win-x64/ACCEPTANCE.md) · [命令及退出码](D:/00-Code/Animusphere-Evidence/K2-R3.2/INTEGRATION-4a6cf2e-win-x64/commands.jsonl) · [扫描数据](D:/00-Code/Animusphere-Evidence/releases/K2-R3.2-4a6cf2e-win-x64-scan-data.zip)。

原 Release 351/351。24 段 360 点次，其中 300 个认证点、60 个未认证或初态拒绝点，状态及空结果保留。支持 R3.1 已验收四种工况及两类轴弯路径，普通入口半波长上限 10000 mm；限定长波资格工程和资源预算以候选报告为准。生产求解入口仍锁定。真实 Incomplete 区段、纯扭转独立分支专门窗口见证、干净断网 Windows 客户机、Linux x64 和 macOS ARM64 为 NotRun。G3-R 冻结 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea` 保持只读。
