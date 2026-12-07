# B-PROD-WIN64 Windows x64 接线验证版

解压整个目录。从此目录双击 `Editor/Animusphere.Desktop.exe`。桌面运行时随包提供。Native 计算依赖 Windows 系统组件及已安装的 Microsoft Visual C++ x64 Runtime（`VCRUNTIME140.dll`）。原生库和清单位于 `Editor/native/win-x64/`，许可在 `notices/`，源码提交及逐文件摘要见 `SOURCE.txt` 和 `SHA256SUMS`。

通过分析菜单查看后端能力及锁状态。可新建、编辑、保存、关闭及重开工程，并浏览冻结参考数据。普通 FSM 和公开主轴入口保持锁定。受控后端验证仅运行内置的 8 阶解析算例，可从包目录用 PowerShell 执行以下命令。将输出指向新的包外目录。

```powershell
Start-Process .\Editor\Animusphere.Desktop.exe -WorkingDirectory (Get-Location) -ArgumentList '--verify-b-production D:/B-product-check' -Wait -PassThru
```

退出码为 0 时，检查 `b-product-check.json` 中的 PID、Job 限额、实际原生加载路径和零发布拒绝记录。
