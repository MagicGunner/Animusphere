# Animusphere Alpha 1 · Windows x64 内部试用

版本 Alpha1-win-x64，源码见 SOURCE.txt。解压整个 ZIP 到可写目录，保留目录结构。无需配置 MATLAB、Python 或 SDK。未签名，仅供内部试用。若系统策略阻止启动，请记录提示并核对校验值，不要关闭安全防护。包内 SHA256SUMS 覆盖交付文件。各程序相互独立，可同时打开。

|双击包根目录文件|也可在包根目录用 PowerShell 执行|内容|
|---|---|---|
|Editor.cmd|`.\Editor\Animusphere.Desktop.exe`|真实输入与截面预览，FSM 锁定|
|Curve.cmd|`.\Curve\Animusphere.BucklingCurve.Prototype.exe`|Synthetic 演示曲线|
|Mode.cmd|`.\Mode\Animusphere.ModePreview3D.App.exe`|冻结 MATLAB 官方 C 型钢振型，或明确标记的合成振型|

## 人工试用清单

- [ ] 截面编辑器保留默认材料与加载，选择方管，ST170 Thickness Index 填 40，点 Apply Standardized ST170，回到顶部点 Validate & Freeze Input Snapshot。检查圆角及闭环节点。默认 4 mm、32 节点/32 条带、Mx=+1 kN·m 的离散中线预览应有 A≈2388.92 mm²，Ixx=Izz≈1.00748×10⁷ mm⁴，节点纵向应力约 ±8.23839 MPa，正为压。细分数量变化会改变这些数值。仅为当前网格的 E 模块属性和参考应力。
- [ ] 把厚度改成负值。网格和旧属性应消失，冻结应被阻止。恢复输入并重新冻结。检查矩形管、槽钢及卷边槽钢预设。两个 Run 按钮始终不可用。顶部 Case ID 是可编辑标签，比较输入用哈希。
- [ ] 曲线程序选择半波长，再选构件实长数据。滚轮缩放、拖动平移、点选查看长度与无量纲系数。检查失败/缺失点有断线。导出 CSV、JSON、PNG 并检查来源。点选只生成联动请求，不会打开另一窗口。极小值仅是候选。
- [ ] 三维程序依次选择冻结 len_020、len_048 和合成 ST170。旋转、滚轮缩放、调整变形倍率、正负号、叠加和动画。检查换例后来源随之更新。导出视口及窗口 PNG，检查来源说明。默认放在启动目录 exports。测试时每次导出间隔至少 1 秒，避免同名覆盖。
- [ ] 对照 screenshots 中实际界面与导出样图，检查当前屏幕缩放、标签截断和动画流畅度。请在无 SDK 的 Windows x64 普通用户环境再试离线启动。

## 使用边界

三维程序读取包内 official_batchcufsm5。不要替换文件。编辑器与曲线、模态没有数据连接。三维放大和动画不代表真实位移或动力分析。外部工程数据导入、自主屈曲求解、主轴加载、规范验算、自动分类、项目保存和批量计算均未开放。ST170 保持 Unclassified / IsEligibleForDesignCodeInput=false。不得将演示结果用于设计。

## 提交意见

请向总控提交版本、文件名、操作系统和屏幕缩放、算例/来源、复现步骤、预期与实际、去敏截图、影响和复现频率。不要发送真实工程内力或凭据。总控录入 docs/reviews/alpha1/ISSUES.md，分为数值正确性、工程模型、软件功能、UI 交互、性能、跨平台或功能增强。下一轮先做同源曲线与振型联动，Alpha 2 才考虑开放通过数值验收的普通 FSM。
