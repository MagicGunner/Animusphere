using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.I;

/// <summary>
/// Headless-safe contract and static source guard tests for Task I (Project Package Storage &amp; Office-free Export).
/// Keeps <c>Animusphere.Cufsm.Tests</c> strictly free of UI/Desktop assembly references while verifying:
/// 1. Core <c>StorageContracts</c> schema metadata and binary descriptor invariants;
/// 2. Presence of all Task I Desktop Storage/Export modules and DI registration extension;
/// 3. Zero UI (Avalonia), Office/COM Interop, or process-culture mutation dependencies inside Storage/Export;
/// 4. Reuse of core <see cref="ProjectPackageManifest"/> and <see cref="EigenvectorBinaryDescriptor"/> without duplication.
/// </summary>
public sealed class StorageContractAndStaticGuardTests
{
    [Fact]
    public void CoreStorageContracts_ExposePinnedVersionAndImmutableBinaryDescriptor()
    {
        Assert.Equal("1.0.0", ContractMetadata.ProjectPackageSchemaVersion);
        Assert.Equal("1.0.0", ContractMetadata.ContractSchemaVersion);

        var descriptor = new EigenvectorBinaryDescriptor(
            EntryPath: "eigenvectors/point-0000.bin",
            TotalDofCount: 76,
            ModeCount: 10,
            IsLittleEndian: true,
            ElementType: "IEEE754-binary64",
            LayoutDescription: "mode-major",
            ContentSha256: new string('a', 64));

        var manifest = new ProjectPackageManifest(
            PackageSchemaVersion: ContractMetadata.ProjectPackageSchemaVersion,
            ContractSchemaVersion: ContractMetadata.ContractSchemaVersion,
            CreatedByVersion: "Animusphere/alpha2",
            PinnedUpstreamCommit: ContractMetadata.PinnedUpstreamCommit,
            CreatedUtc: new DateTimeOffset(2026, 12, 6, 0, 0, 0, TimeSpan.Zero),
            InputSnapshotSha256: new string('b', 64),
            StalenessState: ResultStalenessState.Current,
            ExecutionStatus: ExecutionStatus.NotRun,
            ConvergenceStatus: ConvergenceStatus.NotEvaluated,
            AlgorithmBenchmarkStatus: VerificationStatus.NotRun,
            EngineeringAcceptanceStatus: VerificationStatus.NotRun,
            EigenvectorEntries: [descriptor]);

        Assert.Equal(ResultStalenessState.Current, manifest.StalenessState);
        Assert.Single(manifest.EigenvectorEntries);
        Assert.True(manifest.EigenvectorEntries[0].IsLittleEndian);
        Assert.Equal(76, manifest.EigenvectorEntries[0].TotalDofCount);
    }

    [Fact]
    public void DesktopStorageAndExportDirectories_ContainExpectedModulesAndDiExtension()
    {
        string repoRoot = LocateRepositoryRoot();
        string storageRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Storage");
        string exportRoot = Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Export");

        Assert.True(Directory.Exists(storageRoot), $"Missing Storage directory at '{storageRoot}'.");
        Assert.True(Directory.Exists(exportRoot), $"Missing Export directory at '{exportRoot}'.");

        string[] expectedStorageFiles =
        [
            "AtomicFileWriter.cs",
            "ProjectCatalog.cs",
            "ProjectPackageDtos.cs",
            "ProjectPackageFormat.cs",
            "ProjectPackageMapper.cs",
            "ProjectPackageReader.cs",
            "ProjectPackageWriter.cs",
            "ProjectPathGuard.cs",
            "ProjectStorageOptions.cs",
            "ProjectStoragePort.cs",
            "ProjectStorageServiceCollectionExtensions.cs",
            "RecentProjectsStore.cs"
        ];

        foreach (string file in expectedStorageFiles)
        {
            Assert.True(File.Exists(Path.Combine(storageRoot, file)), $"Missing expected Storage source file '{file}'.");
        }

        Assert.True(File.Exists(Path.Combine(exportRoot, "ResultExporter.cs")), "Missing expected Export/ResultExporter.cs.");

        string diSource = File.ReadAllText(Path.Combine(storageRoot, "ProjectStorageServiceCollectionExtensions.cs"));
        Assert.Contains("AddProjectStorage", diSource, StringComparison.Ordinal);
        Assert.Contains("IProjectStoragePort", diSource, StringComparison.Ordinal);
        Assert.Contains("ProjectCatalog.Create()", diSource, StringComparison.Ordinal);
    }

    [Fact]
    public void DesktopStorageAndExportSources_HaveNoUiOrOfficeDependenciesAndReuseCoreContracts()
    {
        string repoRoot = LocateRepositoryRoot();
        string[] directories =
        [
            Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Storage"),
            Path.Combine(repoRoot, "src", "Animusphere.Desktop", "Export")
        ];

        string[] forbiddenTokens =
        [
            "using Avalonia",
            "Avalonia.",
            "Microsoft.Office.Interop",
            "Interop.Excel",
            "COMException",
            "CultureInfo.CurrentCulture =",
            "CultureInfo.CurrentUICulture =",
            "record ProjectPackageManifest(",
            "record EigenvectorBinaryDescriptor("
        ];

        var csFiles = directories.SelectMany(d => Directory.GetFiles(d, "*.cs", SearchOption.AllDirectories)).ToArray();
        Assert.NotEmpty(csFiles);

        bool referencesManifest = false;
        bool referencesDescriptor = false;

        foreach (string file in csFiles)
        {
            string source = File.ReadAllText(file);
            foreach (string token in forbiddenTokens)
            {
                Assert.DoesNotContain(token, source, StringComparison.Ordinal);
            }

            if (source.Contains("new ProjectPackageManifest(", StringComparison.Ordinal))
            {
                referencesManifest = true;
            }

            if (source.Contains("EigenvectorBinaryDescriptor", StringComparison.Ordinal))
            {
                referencesDescriptor = true;
            }
        }

        Assert.True(referencesManifest, "Storage must reuse core ProjectPackageManifest.");
        Assert.True(referencesDescriptor, "Storage must reuse core EigenvectorBinaryDescriptor.");
    }

    private static string LocateRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Animusphere.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException($"Could not locate Animusphere.slnx above '{AppContext.BaseDirectory}'.");
    }
}
