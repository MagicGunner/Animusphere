# K2-ST170-RELIABILITY 开工见证

Windows x64，基线 d4a9dc4e41a27ef4841a4c8df1005f21f95f47db。新证据根 D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1。用签发 SDK 10.0.116 锁定还原，按 Verify-ST170.ps1 的 Check.targets 编译验证主机，复制已核验的冻结 DLL。执行 Animusphere.Desktop.exe <新目录>/baseline trace。执行 python compare_reliability.py <旧目录> <新目录> baseline 生成历史身份表。原始数据仅作输入。

1. 48 阶轴压点所有单元局部 K/G 均逐项对称。首个不对称几何项出现在条带 2 旋转后（相对 Frobenius 2.10437e−18），弹性项首见于条带 9（7.75291e−18）。两侧独立执行 ΓAΓᵀ 时的浮点乘法次序不同。组装后 K/G 的相对不对称量为 1.509097e−18 / 7.149015e−20。48 个自由度全部保留，约化为恒等映射。原矩阵重根对舍入敏感，冻结全谱认证报告 Block0Failed(ComplexSpectrum)。逐层原矩阵见 baseline/*.trace，独立全谱只用于比较。
2. 固定正负 N 的 i=0、i=1 与轴压 i=0 共五点，本机重新组装的 K/G/F 与历史 JSON 各元素相等。i=0 两点均在预载全谱拒绝、零模态，移位阶段未执行。i=1 两点均进入移位求解并返回已认证模态。分类为预载认证不足。历史 32 项与纯压 61 项按原始输入逐点索引在 final/baseline-history.csv。
3. R2025b 从冻结提交重新归档并独立组装。运行 reference(upstream,out) 和 convergence(out,report)。2/4→3/6 的三厚度纯弯最低值依次变化 5.897671%、4.726341%、3.713067%，最低采样索引分别保持 2、3、3。共同位移子空间最小余弦平方均超过 0.9993。属于截面离散误差，三次粗网格不足以认证收敛。纯压最低值均在长波端。独立参考的扫长和网格结果分别记录于 final/sampling.csv、final/meshes.csv。
