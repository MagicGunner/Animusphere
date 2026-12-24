# Third-party notices · 第三方声明

The [MIT license](LICENSE) covers original Animusphere code and documentation. Third-party code, data, fonts and tools retain their own terms. Keep applicable upstream notices with redistributed material.

[MIT 许可证](LICENSE)适用于 Animusphere 原创代码及文档。第三方代码、数据、字体与工具沿用各自许可。再分发相关内容时请保留适用的上游声明。

| Material / 材料 | Origin and terms / 来源及许可 |
| --- | --- |
| CUFSM | Copyright (c) 2023 Benjamin W. Schafer. [MIT full text / 许可全文](reference/licenses/CUFSM-MIT.txt) · [Source inventory / 源文件清单](reference/manifests/snapshot.tsv) · `ab449cef8d05bb489df591d2e5b4e74571a793f5` |
| Native numerical libraries / 原生数值库 | [OpenBLAS 0.3.30](docs/tasks/G3/notices/OpenBLAS-0.3.30-LICENSE.txt) · [LAPACK 3.12.0](docs/tasks/G3/notices/LAPACK-3.12.0-LICENSE.txt) · [LAPACKE](docs/tasks/G3/notices/LAPACKE-LICENSE.txt) · [Reference BLAS](docs/tasks/G3/notices/Reference-BLAS-LICENSE.txt) |
| Managed dependencies / 托管依赖 | [Direct versions / 直接依赖版本](Directory.Packages.props) · [Core lock](src/Animusphere.Cufsm/packages.lock.json) · [Desktop lock](src/Animusphere.Desktop/packages.lock.json) · [Test lock](tests/Animusphere.Cufsm.Tests/packages.lock.json) |
| pyCUFSM | [LGPL-3.0](https://github.com/brookshsmith/pyCUFSM/blob/7e5a25aedff60ea23d76cd64f3d82bede43131fe/LICENSE) · External comparison only / 仅作外部对照，见 [ADR-0006](docs/adr/ADR-0006-p2.md) |

This index describes the source tree. Before redistributing a binary, check the exact contents, including runtime, transitive dependencies and embedded fonts, against the accompanying licenses and notices. See the [native dependency review](docs/tasks/G3/supply-chain.md).

本页是源码仓库的声明索引。再分发二进制包前，需按实际包内运行时、传递依赖和内嵌字体逐项核对许可与通知。参见[原生依赖审查](docs/tasks/G3/supply-chain.md)。
