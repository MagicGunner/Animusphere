# Animusphere

**Open-source finite strip analysis for elastic buckling of thin-walled steel sections**

English · [简体中文](README.zh-CN.md) · [Download for Windows x64](https://github.com/MagicGunner/Animusphere/releases/download/v1.0.1-win-x64/Animusphere-V1.0.1-Windows-x64.zip) · [v1.0.1 release](https://github.com/MagicGunner/Animusphere/releases/tag/v1.0.1-win-x64) · [MIT](LICENSE)

How does a lipped channel buckle as the half-wavelength changes? Animusphere lets you select a point on the buckling curve and inspect the corresponding 3D mode, critical load and numerical checks together. The desktop application uses C# and Avalonia. The finite strip solver runs locally without MATLAB.

![3D mode of a lipped channel with the undeformed outline and relative displacement scale](docs/tasks/ALPHA-M/screenshots/02-len020-en.png)

*Archived Alpha viewer showing a frozen CUFSM reference mode at 95.63 mm half-wavelength. Color indicates relative displacement. The v1.0.1 interface differs.*

## Run your first analysis

1. Download the [portable ZIP](https://github.com/MagicGunner/Animusphere/releases/download/v1.0.1-win-x64/Animusphere-V1.0.1-Windows-x64.zip) and [SHA-256 file](https://github.com/MagicGunner/Animusphere/releases/download/v1.0.1-win-x64/Animusphere-V1.0.1-Windows-x64.zip.sha256). Run the command below in your download directory. Compare the hash before extracting the entire archive.
2. On Windows x64 with the Microsoft Visual C++ x64 Runtime installed, launch `Editor/Animusphere.Desktop.exe`. Keep the surrounding directories intact.
3. Open `examples/卷边C型钢_纯压.animusphere` (lipped channel under axial compression). Click **计算** on the toolbar. On the curve page, select a point that passed the solver checks.
4. Read the critical axial force in N and compressive stress in MPa. Select a longer half-wavelength and compare the mode shapes. Save a copy and reopen it. Changing the inputs makes previous results stale, so rerun the analysis.
5. To compare load paths on the same section, open the three `ST170` examples for compression, bending and proportional combined loading. Export results as CSV or JSON, or save a plot.

```powershell
Get-FileHash .\Animusphere-V1.0.1-Windows-x64.zip -Algorithm SHA256
```

`35d2e984a9f5bef4157ca58c44bb56216e2714de8f2385bbb4950978b9e2ad1c`

If a native library fails to load, check the runtime and extraction first. For solver failures, open **视图 → 打开计算日志文件夹**. Keep diagnostic archives private as they may contain model data. See the bundled `START.md` and [Windows guide in Chinese](docs/V1-WINDOWS-USER.md).

## What the results mean

The finite strip method (FSM) divides a section into longitudinal strips. At each sampled half-wavelength, the solver computes load factors and mode shapes. A point on the signature curve therefore has both a critical value and a deformation pattern.

![Signature curve from the archived reference viewer](docs/tasks/ALPHA-UI/screenshots/04-curves-official-frozen-en-dark-zoomed.png)

*Alpha viewer with frozen reference data. A curve minimum alone cannot establish a mode family.*

| Analysis | Verified scope in v1.0.1 |
| --- | --- |
| Half-wavelength scan | Connected open paths or single closed cells. Simply supported ends, one longitudinal term, 40–10,000 mm, 2–60 initial points, matrix order up to 240. |
| Loading | Compression, positive Mx bending and supported combinations with proportional loading or fixed axial force. Default steel has E = 210,000 MPa and ν = 0.30. |
| Physical member length | Limited to validated presets. Half-wavelength and member length are distinct inputs. |
| Classification | Constrained FSM participation is available for selected sharp-cornered equal-flange lipped channels and load cases. Unclassified modes remain visible. Automatic local, distortional and global critical values are unavailable. |

**Use these results for elastic buckling studies.** Design resistance and code compliance require separate checks. Clean offline Windows, macOS and Linux were outside this release’s acceptance tests.

## Numerical validation

The [v1.0.1 comparison report](docs/reviews/v1.0.1/generality.md) records independent section reconstruction and assembly using MATLAB R2025b and CUFSM. The study covered **384 sample points and 3,840 modes** across 20 runs with 19 distinct inputs, including a repeated case.

| Reference solution | Maximum relative error bound |
| --- | ---: |
| Symmetric reciprocal formulation | 4.478 × 10⁻⁶ |
| Generalized QZ | 3.060 × 10⁻⁶ |

These comparisons use matching models. Refining one channel mesh from order 132 to 184 changed the first root by up to 0.118% at shared points. Check mesh convergence separately.

For the theory behind general boundary conditions and constrained finite strips, see [Li & Schafer (2010)](https://scholarsmine.mst.edu/isccss/20iccfss/20iccfss-session1/2/) in the CCFSS proceedings.

[Algorithm notes](docs/03-port.md) · [Validation methodology](docs/06-validation.md) · [Release notes](CHANGELOG.md) · [Roadmap](docs/07-roadmap.md)

## Build and contribute

Use the [.NET 10 SDK specified in global.json](global.json) from the repository root. These [CI commands](.github/workflows/ci.yml) build the solution and run the core and contract tests. For a ready-to-run desktop environment with native dependencies, use the release ZIP.

```powershell
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --verbosity normal
```

[Report an issue](https://github.com/MagicGunner/Animusphere/issues) with the version, OS, steps and a synthetic example. For numerical differences include units, mesh, boundary conditions, loading and an independent reference. Read the [contribution rules](AGENTS.md) and [project index](README.zh-CN.md#项目文档) before changing code.

Original work is covered by the [MIT License](LICENSE). Credit to Benjamin W. Schafer and the CUFSM contributors for the reference implementation. See [CUFSM’s license](reference/licenses/CUFSM-MIT.txt) and [third-party notices](THIRD_PARTY_NOTICES.md).
