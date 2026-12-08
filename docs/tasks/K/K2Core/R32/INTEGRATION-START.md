# K2-R3.2 · Windows x64 长波特征曲线

解压完整 ZIP 后双击 `Editor.cmd`。进入「打开」并选择 `examples/R32` 下的工程。它们由本包 EXE 使用真实 G3-R 求解并保存；文件名的 before、20k、40k 表示该模型的验证采样段，扫描范围是半波长而非构件长度。六条路径为纯压、纯弯、固定 ±500 N 轴弯、同比例 ±500 N 与 +100000 N·mm 轴弯。核验模型为尖角卷边 C，外尺寸 100×60×12 mm，板厚 0.8 mm，各板三等分、简支 S–S、m=1。

1. 打开 `bending-baseline.animusphere`，查看曲线中的 10000 mm 上界最小值。另打开 `bending-valley.animusphere` 看约 55.923 mm 的内部谷；边界点不带内部谷收敛标记。
2. 打开 `axial-crossing.animusphere` 查看约 14590 mm 的整簇及不同原始模态。在曲线选点或分支详情选择原模态号，再查看对应的三维。
3. 打开 `fixed-compression-20k.animusphere`、`fixed-tension-40k.animusphere` 查看未认证、初始状态未能确定及端点无可选模态。 `bending-budget.animusphere` 展示真实扫描的谷值加密预算状态。
4. 曲线可导出 CSV 和 JSON。用「另存为」保存工作副本，通过同版程序退出并重开可恢复当前认证结果及关联模态。
5. 普通「运行 K2 内部计算」仍允许 40–10000 mm，初始最多 60 点、含加密最多 108 点、最多 5 轮加密、3 分钟应用期限。随包更长的工程是固定模型的隔离验证记录，普通入口仍按 10000 mm 判定；为这些研究记录复跑同组真实计算，调用交付目录的 `Editor\Animusphere.Desktop.exe --verify-k2-r32-product <新的空输出目录>`，该命令只执行内置案列，最高到 40000 mm，沿用冻结 G3-R 限制。任何已测上限之间的点继续依赖逐点认证。

整体弯曲、扭转、弯扭以及未判定属于专项分支证据，普通 FSM 模态的 cFSM 分类保持未分类。生产入口保持锁定。Windows x64 为本轮交付平台。
