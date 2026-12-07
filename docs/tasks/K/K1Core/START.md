# Animusphere K1-Core · Windows x64

解压整个包，双击 `Editor.cmd`，或从解压根目录运行 `Editor/Animusphere.Desktop.exe`。包内含桌面运行时。桌面可编辑现有开口、闭口预设并浏览冻结参考。正式普通 FSM 入口保持锁定。

核心验收使用随包 EXE 的 `--verify-k1-core` 参数，并传入一个新的证据目录。该入口验证预设、自定义板件、几何诊断、材料和端部、工程重开以及结果失效。

```powershell
$evidence = Join-Path (Get-Location) 'k1-core-evidence'
Start-Process -FilePath .\Editor\Animusphere.Desktop.exe -WorkingDirectory (Get-Location) -ArgumentList @('--verify-k1-core', ('"' + $evidence + '"')) -Wait
```

`SOURCE.txt` 记录源码提交，`SHA256SUMS` 记录包内每个文件的摘要。冻结 B 资产沿用已签的 Windows 候选包。
