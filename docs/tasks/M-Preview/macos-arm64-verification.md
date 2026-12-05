# Animusphere · M-Preview macOS ARM64 实机验证清单（Blocked）

- **当前状态**：**Blocked**（当前开发主机为 Windows x64，缺少原生 Apple Silicon `osx-arm64` 实机，严禁以 Windows 通过替代 macOS 验收）。
- **前置条件**：Apple Silicon Mac（`osx-arm64`）、原生 `.NET 10.0.115`（或兼容补丁）ARM64 SDK、本地 GUI 登录会话。

## 补测命令

```bash
cd experiments/M-Preview
chmod +x scripts/run-macos-arm64.sh
./scripts/run-macos-arm64.sh
```

## 待核验项目

1. `dotnet test Animusphere.ModePreview3D.slnx -c Release` 全部 23 项测试通过（0 警告 0 错误）。
2. `osx-arm64-benchmark.csv` / `.json` 中 1080p 10k 三角形交互帧时 **P95 ≤ 33 ms**，并记录 100k 与 Retina 2.0× 分辨率表现。
3. `osx-arm64-ui-verification.json` 确认 Retina `RenderScaling`、`WriteableBitmap` 拷贝耗时、100 次切换无内存/位图泄漏（`ActiveBitmapsAtEnd == 2`）、`DepthOcclusionPickVerified == true`、`ViewResetVerified == true`。
4. 人工目视复核 `docs/tasks/M-Preview/screenshots/macos-arm64/` 中导出的全窗口与视口截图，确认中文字体、色带图例、节点标记、条带网格与正负模态方向正常。
