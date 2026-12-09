# Windows 开发工具链 · 2026-12-09

后续开发与新增数值验证使用新机 Windows x64。项目本地 SDK 为 `D:/00-Code/Animusphere-Toolchain/dotnet/dotnet.exe`，沿用仓库 `global.json` 和 NuGet 包锁。

| 工具 | 实际版本 |
| --- | --- |
| .NET SDK | 10.0.116 x64 |
| MATLAB | R2025b 25.2.0.2998904，win64，已通过基础批处理和许可证检查 |
| Python | 3.11.2 x64 |
| Git for Windows | 2.52.0.windows.1 |
| PowerShell | 7.6.9 |
| G3-R | 冻结提交 `f7eba00746c79c2f1c43b12ab38ad7c6cc3d27ea`，ABI v1，DLL SHA-256 `c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50` |
| VC++ x64 运行库 | `VCRUNTIME140.dll` 14.51.36247.0，实机原生求解通过 |

新增验证记录实际版本、命令和退出码。遇到 MATLAB 或 Python 兼容差异时，先用最小见证核对输入、矩阵和判定。仅在发现明确且无法解决的兼容问题时考虑安装 R2026b 或 Python 3.11.9。复用已验证的 G3-R DLL，确需原生重编译时补齐 MSVC、CMake。

保留原冻结基准、历史验收和失败证据。新复算写入独立目录，沿用原验收门槛。后续工作树优先使用 `D:/00-Code/Animusphere-Worktrees/` 的实体目录。计算临时环境与大型产物优先放在 D 盘。回归覆盖实际改动与必要依赖。
