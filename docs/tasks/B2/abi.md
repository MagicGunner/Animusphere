# G3 隔离 C ABI v1 与资源预算

只用于 [B2 第二项](native.md) 允许的本地试验。以下是待实现和待验证的规范。跨 ABI 的任何不兼容变化须另签版本。C# 通过 LibraryImport、显式 Cdecl 和固定解析器调用自建 shim。只在独立工作进程中装载，禁止在产品进程探测。所有 RID 同一接口。

## 导出与内存

```c
#include <stdint.h>
uint32_t as_g3_abi_v1(void);
int32_t as_g3_query_v1(int32_t op, int32_t n, int32_t ld,
                       uint64_t work_cap_bytes, uint64_t *work_bytes,
                       int32_t *info);
int32_t as_g3_run_v1(int32_t op, int32_t n, int32_t ld,
                     const double *k, uint64_t k_count,
                     const double *kg, uint64_t kg_count,
                     uint64_t work_cap_bytes, double *out, uint64_t out_count,
                     int32_t *ilo, int32_t *ihi, int32_t *info);
```

- 符号按上列拼写，C linkage，无名称修饰。Windows 导出 cdecl，Unix 默认 C ABI。probe 返回 0x00010000。只支持 64 位小端、IEEE binary64、LAPACK LP64（整数及 LOGICAL 32 位，指针 64 位，不依赖 C long）。构建时断言宽度，启动时核对同构建 OpenBLAS 配置、禁用 USE64BITINT、库版本与线程数，失败即退出。禁止裸 Fortran P/Invoke。只调用本构建 LAPACKE_*_work 的列主序分支，由匹配的生成头和库处理 Fortran 字符隐藏长度、符号及逻辑类型。不得混用别处的头文件。
- n 为自由阶数，1…240。所有 leading dimension 恰为 n。两输入各 n² 个 double，偏移 i+j·ld，零基。唯一输出长度 2n²+7n+2 个 double。标量输出各一个。所有指针必填、自然对齐、区间不得重叠。两端先验证 op、n、ld、预算、容量与地址区间，所有乘加、字节数和指针末端用 checked 或等价防溢出检查，再转 size_t / lapack_int。实际分配长度由调用方保证，C 不能验证任意指针可读写。
- 编排层在排列转换和缩放前保存原始自由对及哈希。调用方借出并固定缓冲直到同步返回，shim 不持有指针。传入的是本次变换后的 K、Kg，shim 扫描非有限并复制到可覆盖的两块私有工作矩阵。查询时用同尺寸合法临时缓冲。任何路径原输入字节不变。临时分配由 shim 在同一模块释放，输出由调用方分配和释放。不跨界传字符串、对象、结构、回调、异常或分配器。

## 算法与输出

|op|固定选项|矩阵顺序与用途|
|---|---|---|
|1 DSYGVD|ITYPE=1, JOBZ=V, UPLO=L|A=Kg, B=K。先验证整对严格对称与 K 正定。求 μ，保存 (αr,αi,β)=(1,0,μ)，右列取覆盖后的 A。非零未获认证前禁止除法。|
|2 DGGEVX|BALANC=N, JOBVL=V, JOBVR=V, SENSE=B|A=K, B=Kg。保留全部齐次量、左右列、条件和尺度。|
|3 DGGEV|JOBVL=V, JOBVR=V|A=K, B=Kg。比较路径，不能单独准入。|

out 顺次为 αr、αi、β、LSCALE、RSCALE、RCONDE、RCONDV（各 n），ABNRM、BBNRM（各 1），VL、VR（各 n²，列主序）。原生顺序原样保留。op 2 返回 LAPACK 的一基 ILO/IHI，其余 op 两者为 0。op 1 的 VL 及 op 1/3 的尺度、条件、范数槽清零且标不可用，不能读作零估计。共轭对遵循 LAPACK 正虚部在前，两列分别为实部和虚部，左右分别重建。异常值留诊断，禁止压成实根。β=0、极小 β 和 0/0 必须区分。输入倍率、合同变换和排序置换由编排层处理，shim 不截根、不认证、不自动换路。

## 查询与错误

query 用 LWORK=-1，op 1 同时 LIWORK=-1。返回实际计划分配的 WORK、IWORK、BWORK 总字节数，含对齐。run 重新查询并以调用方传回的 work_bytes 为上限。两次都拒绝非整数、非有限、非正、低于下界、超 INT32_MAX、溢出或超预算的查询值。无整数查询的例程按固定下界分配。禁止超预算后偷偷改用更小工作区。

|op|最少 double WORK|最少 int32 IWORK|最少 int32 BWORK|
|---|---|---|---|
|1|n=1 时 1，否则 1+6n+2n²|n=1 时 1，否则 3+5n|0|
|2|max(10n, 2n²+8n+16)|n+6|n|
|3|8n|0|0|

依据为锁定包的 [DSYGVD](https://github.com/OpenMathLib/OpenBLAS/blob/993fad6aebbce34a97d3f8c34d6d79d35b64cc48/lapack-netlib/SRC/dsygvd.f)、[DGGEVX](https://github.com/OpenMathLib/OpenBLAS/blob/993fad6aebbce34a97d3f8c34d6d79d35b64cc48/lapack-netlib/SRC/dggevx.f)、[DGGEV](https://github.com/OpenMathLib/OpenBLAS/blob/993fad6aebbce34a97d3f8c34d6d79d35b64cc48/lapack-netlib/SRC/dggev.f)。查询和计算均保存 LAPACKE 返回码，负数按含 matrix_layout 的 C 参数序号解析，另识别库保留错误码。未调用时 info=INT32_MIN，指针校验失败时不得写任何输出。

返回码 0 仅表示本次调用完成。1 参数/尺寸，2 非有限或结构不符，3 容量/溢出/预算，4 分配失败，5 查询异常，6 LAPACKE 非零返回，7 内部错误。调用失败时除已安全写入的 info 外一律丢弃，禁止发布部分谱。任何进程崩溃、协议错误、缺符号、版本不符或未知返回码都在父进程记失败。取消记 Cancelled。无自动重试，数值升级只能由外层按 CERT 规则显式记录。

## 预算 v1

依据 [G2 单机观测](../G2/selection.md) 的最高 240 阶，VX-N 约 275 ms、证书约 29.2 s、区间进程峰值 227168256 B。以下是 B2 设定的试验上限，未对新库或其他平台测量。1 MiB = 2²⁰ B。

|RID|阶数 / 并发对 / 数值线程|工作区 / 显式双精度阶段缓冲 / 工作进程树峰值|单次双精度 / 全对含认证 / 一批墙钟|
|---|---|---|---|
|win-x64|240 / 1 / 1|16 / 32 / 512 MiB|10 s / 120 s / 2 h|
|osx-arm64|240 / 1 / 1|16 / 32 / 512 MiB|10 s / 120 s / 2 h|
|linux-x64|240 / 1 / 1|16 / 32 / 512 MiB|10 s / 120 s / 2 h|

最少两输入、两副本、两向量矩阵及标量数组共 8(6n²+7n+2) B，n=240 时 2778256 B。此时 op 1/2 最小工作区分别为 937940 / 939032 B，未含对齐。实际查询、转换副本、保留原对、输出、临时分配和 IPC 均计入 32 MiB，工作区包含在内。分配前逐项记账，资源不足直接拒绝。库内部、运行时和证书进程计入 512 MiB。证书精度上限 288 bit，精确运算另受同一时间与内存上限约束，由 CERT 提供可执行的预算判据。

父进程使用单调时钟，预取消不启动，每阶段检查，运行中取消即作废本对，最多等 1 s 后终止隔离进程树并等待回收。禁止从别的线程释放缓冲、卸载库或中断 Fortran。成功提交前复查取消和预算。Windows 用 Job 限制提交内存并记录峰值工作集，Linux 用 cgroup v2 限额并记录 memory.peak，macOS 用进程树监督与峰值 RSS 记录。三者指标分别报告，采样不能证明硬上限。没有可靠限额或峰值证据时该 RID 的预算验收 Blocked，只做有界小例，禁止完整批跑。超限保留现场摘要并拒绝，未跑项 NotRun。不得扩大阶数或删尾谱适配预算。

## G3 必测

每 RID 用同一离线 CLI 留原输入与返回后哈希、计数、成本和退出码。先测错架构/路径/版本、依赖缺失、ILP64、短缓冲、别名、错 ld、0/241/INT_MAX、NaN、损坏查询、超限、INFO 正负、预取消/运行中取消、崩溃后回收与重复调用。再用 n=1、非对称可识别转置的小对、共轭对、奇异 Kg、公共核、近重根及极小 β 验选项、向量布局和原对残差。记录冷启动、预热后三次及峰值，最大阶实测。完整试验须等 CERT 与 J-R，保留 179 对及拒绝、J 实际输入、C-R 独立候选和 N2 门槛。
