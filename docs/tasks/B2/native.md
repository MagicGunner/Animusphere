# B2 第二项签署 · 隔离原型

2026-12-06，B2 审定 **可开工，仅限 G3 隔离源码原型**。总控独立复核并书面签发 B-G 完整集成 SHA 后，可在 experiments/G3 和 docs/tasks/G3 建独立 .NET 10 CLI、薄 C 封装和试验测试，不进解决方案或生产依赖。B2 未签发 B-G。**拒绝现成二进制、产品接入与分发**。

|审定对象|决定|停止条件|
|---|---|---|
|[C ABI v1](abi.md)|允许按固定导出、LP64、单线程、私有副本和进程隔离实现|接口、整数宽度或调用边界变化须重审|
|供应链|允许用下列固定源码和已获准的本机工具链自建，逐 RID 先形成并核验清单|无确切许可、版本、配置、哈希或依赖闭包时禁止装载该 RID。缺工具链记 Blocked，不自动安装或替换|
|资源|批准三 RID 相同的 [试验预算](abi.md#预算-v1)|超限停止该路径。无可靠资源测量不得验收，禁止按 G2 离线选路表返回结果|

## 锁定源材料

只读核对 [OpenBLAS v0.3.30 归档](https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30)，24699801 B，PAX comment 为 993fad6aebbce34a97d3f8c34d6d79d35b64cc48。包内 ILAVER 与 CMake 报 LAPACK 3.12.0，使用该树内代码和配套 LAPACKE。不能替换为另一份同版本发行物。归档摘要用于复核一致性，未验证发布者签名。

|归档内路径|SHA-256|
|---|---|
|整个 tar.gz|27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d|
|[LICENSE](https://github.com/OpenMathLib/OpenBLAS/blob/993fad6aebbce34a97d3f8c34d6d79d35b64cc48/LICENSE)|190b5a9c8d9723fe958ad33916bd7346d96fab3c5ea90832bb02d854f620fcff|
|[lapack-netlib/LICENSE](https://github.com/OpenMathLib/OpenBLAS/blob/993fad6aebbce34a97d3f8c34d6d79d35b64cc48/lapack-netlib/LICENSE)|978539245c405775bf347b1256c36df4daf8b69a64b099e94b1d53742201621e|
|[lapack-netlib/LAPACKE/LICENSE](https://github.com/OpenMathLib/OpenBLAS/blob/993fad6aebbce34a97d3f8c34d6d79d35b64cc48/lapack-netlib/LAPACKE/LICENSE)|871f415ebd2fd06c7ab8cc3c0016aa2d26b918622345116e2d0c740b688d4843|
|reference/LICENSE|c1ceeff23f242ddac805ba9d332f58b559454ec00447e65540c0e818f7de69da|
|lapack-netlib/INSTALL/ilaver.f|23bd25e2d3dae59da0ae2913ab02c034cc3408433a04bdf6de263d5ed53ce00a|

前三份许可均含 BSD 三条款。分别保留 OpenBLAS Project、Tennessee 及其研究基金会、UC Berkeley、Colorado Denver 和 Intel 等实际版权、条件、免责声明、不得背书和 LAPACK 的知识产权声明。以上三份未要求提供产品源码。参考 BLAS 要求署名，修改时更名并注释。逐文件核对编入的内核、生成代码、静态对象和额外通知，不能用顶层许可推定整个包。禁用 ReLAPACK、OpenMP、线程池、外部 BLAS、ILP64 和 fast-math。锁定最低指令集与浮点选项，保留完整构建日志和链接映射，核验实际配置。

[研究库清单](../G2/libs.json) 的 SciPy LP64 和 NumPy ILP64 是不同私有发行物，均拒绝复制、装载或分发。禁止引入 MATLAB/MKL、pyCUFSM、Python wheel、FLINT 或额外数值运行库。CERT 如需新库，先另审。逐文件核对 libgfortran、libgcc 等实际许可及 [GCC 运行库例外](https://www.gnu.org/licenses/gcc-exception-3.1.html) 的适用编译过程。不得把例外自动套给 [libquadmath](https://gcc.gnu.org/onlinedocs/gfortran/Link-Options.html)。涉及 LGPL 时核对对应源码、修改、替换/重链接和调试权利。未明确义务与履行方式即拒绝打包。

## 逐平台准入表

三个 RID 的源码许可结论相同。T 中没有 G3 自建产物或递归 SBOM。以下是待核对清单，不代表检测到这些依赖或批准其许可证。

|RID|装载前的证据及限制|当前二进制许可 / 运行|
|---|---|---|
|win-x64|PE AMD64，dumpbin /DEPENDENTS、/IMPORTS 递归检查。锁定 UCRT、实际 MSVC 或 MinGW/Fortran 运行库及可能的 winpthreads，核对厂商再分发清单和通知。绝对路径 + DLL_LOAD_DIR/SYSTEM32，拒绝 PATH 抢占。检查签名状态。|Blocked / NotRun|
|osx-arm64|Mach-O arm64，otool -L/-l 和 codesign 核验架构、install name、rpath、签名及最低 OS。限定受控 @loader_path 和明确系统项。核对 Apple SDK 使用条件和第三方 Fortran 依赖，不复制系统库或替换为 Accelerate。分发另验公证。|Blocked / Blocked，无实机|
|linux-x64|ELF x86-64，readelf -h/-d/-V 递归核对 SONAME、RUNPATH、glibc 符号版本和最低发行版。限定受控 $ORIGIN 和系统项。核对系统 glibc、动态加载器与实际 GCC 运行库，禁止捆绑未知 libc。|Blocked / Blocked，无实机|

G3 每 RID 分别交付 SPDX 或 CycloneDX SBOM、锁定清单和本地通知目录。逐项列组件名、版本、上游/源码/补丁 SHA、工具链和参数、相对路径、二进制 SHA-256、依赖边、静态/动态/系统归属、许可全文与摘要、版权、源码供应及维护责任。系统项固定 OS/镜像和模块身份。先查静态依赖、架构和签名策略，再在不可写的专用目录中核对文件身份、摘要和路径，排除链接逃逸、替换竞态、同名预加载及环境注入。装载后复核实际模块，断网且无 Python/MATLAB 时重复。无签名的本地自建件仅可在可追溯的隔离构建环境试验，禁止外发。

单个 RID 的失败只停该平台试验和依赖全平台的验收。保留托管回归和锁定，不阻断 B-L、CERT、J-R 或产品 A1。

## 源材料复核

Python 3.11.9 在内存中读取 tar.gz，未解包到磁盘、安装或执行上游代码。以下脚本可通过标准输入传给 python -，联网仅取公开源码。

```python
import hashlib, io, tarfile, urllib.request
url = "https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30"
b = urllib.request.urlopen(url, timeout=45).read(30000000)
assert hashlib.sha256(b).hexdigest() == "27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d"
with tarfile.open(fileobj=io.BytesIO(b)) as t:
    print(len(b), t.pax_headers)
    for m in t.getmembers():
        if m.isfile() and m.name.endswith(("/LICENSE", "/ilaver.f", "/dggevx.f", "/dsygvd.f", "/dggev.f")):
            v = t.extractfile(m).read()
            print(m.name, hashlib.sha256(v).hexdigest())
```
