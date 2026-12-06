using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.B;

public sealed class ArchitectureDependencyTests
{
    private static readonly string[] ForbiddenCoreAssemblyPrefixes =
    [
        "Avalonia",
        "Animusphere.Desktop",
        "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Hosting",
        "DocumentFormat.OpenXml",
        "Microsoft.Data.Sqlite",
        "System.Data.SQLite",
        "System.Net.Http",
        "System.Net.Sockets",
        "WindowsBase",
        "PresentationCore",
        "PresentationFramework"
    ];

    // Use assembly identity, not vendor namespaces. New dependencies are private
    // by default, including types hidden in generic constraints or nested arrays.
    private static readonly HashSet<Assembly> PublicApiAssemblies =
    [
        typeof(ContractMetadata).Assembly,
        typeof(object).Assembly,
        typeof(SortedDictionary<,>).Assembly,
        typeof(System.Numerics.Complex).Assembly
    ];

    private const BindingFlags DeclaredMembers = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static bool Exposed(MethodBase member) =>
        member.IsPublic || member.IsFamily || member.IsFamilyOrAssembly;

    private static bool Exposed(Type type) =>
        type.IsPublic || ((type.IsNestedPublic || type.IsNestedFamily || type.IsNestedFamORAssem) &&
                          Exposed(type.DeclaringType!));

    [Fact]
    public void CoreAssembly_MustNotReferenceForbiddenUiDiStorageOrNetworkAssemblies()
    {
        Assembly coreAssembly = typeof(ContractMetadata).Assembly;
        AssemblyName[] referenced = coreAssembly.GetReferencedAssemblies();

        foreach (AssemblyName reference in referenced)
        {
            string name = reference.Name ?? string.Empty;
            foreach (string forbiddenPrefix in ForbiddenCoreAssemblyPrefixes)
            {
                Assert.False(
                    name.StartsWith(forbiddenPrefix, StringComparison.OrdinalIgnoreCase),
                    $"Animusphere.Cufsm must not reference forbidden assembly '{name}' (matched prefix '{forbiddenPrefix}').");
            }
        }
    }

    [Fact]
    public void CorePublicApi_MustNotExposeThirdPartyMatrixUiOrContainerTypes()
    {
        Assembly coreAssembly = typeof(ContractMetadata).Assembly;
        Type[] exportedTypes = coreAssembly.GetTypes().Where(Exposed).Concat(coreAssembly.GetForwardedTypes()).ToArray();
        Assert.NotEmpty(exportedTypes);

        var violations = new List<string>();

        foreach (Type type in exportedTypes)
        {
            CheckType(type, type.Name, violations);
            CheckConstraints(type.GetGenericArguments(), type.Name, violations);
            CheckType(type.BaseType, $"{type.FullName} (BaseType)", violations);
            foreach (Type iface in type.GetInterfaces())
            {
                CheckType(iface, $"{type.FullName} (Interface)", violations);
            }

            foreach (FieldInfo field in type.GetFields(DeclaredMembers)
                .Where(f => f.IsPublic || f.IsFamily || f.IsFamilyOrAssembly))
            {
                CheckType(field.FieldType, $"{type.FullName}.{field.Name}", violations);
            }

            foreach (PropertyInfo prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                CheckType(prop.PropertyType, $"{type.FullName}.{prop.Name}", violations);
            }

            // Includes property/indexer and event accessors, also on extensible types.
            foreach (MethodInfo method in type.GetMethods(DeclaredMembers).Where(Exposed))
            {
                CheckConstraints(method.GetGenericArguments(), $"{type.FullName}.{method.Name}", violations);
                CheckType(method.ReturnType, $"{type.FullName}.{method.Name} (return)", violations);
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    CheckType(parameter.ParameterType, $"{type.FullName}.{method.Name}({parameter.Name})", violations);
                }
            }

            foreach (ConstructorInfo ctor in type.GetConstructors(DeclaredMembers).Where(Exposed))
            {
                foreach (ParameterInfo parameter in ctor.GetParameters())
                {
                    CheckType(parameter.ParameterType, $"{type.FullName}..ctor({parameter.Name})", violations);
                }
            }
        }

        Assert.True(violations.Count == 0, $"Forbidden third-party types leaked into public API:\n{string.Join("\n", violations)}");
    }

    [Fact]
    public void ApiGuardDetectsForeignAssembliesInsideArraysAndConstraints()
    {
        var violations = new List<string>();
        CheckType(typeof(IReadOnlyList<FactAttribute[]>), "array", violations);
        CheckConstraints(typeof(Constrained<>).GetGenericArguments(), "constraint", violations);
        Assert.Contains(violations, v => v.Contains("array -> Xunit.FactAttribute", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("constraint -> Xunit.FactAttribute", StringComparison.Ordinal));
    }

    private sealed class Constrained<T> where T : FactAttribute { }

    [Fact]
    public void CoreMustKeepNativeEntryPointsInTheIsolatedPrototype()
    {
        var imports = typeof(ContractMetadata).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(DeclaredMembers))
            .Where(m => (m.Attributes & MethodAttributes.PinvokeImpl) != 0);
        Assert.Empty(imports);
    }

    [Fact]
    public void SolutionAndProjects_MustSatisfyThreeProjectUnidirectionalDependencyGraph()
    {
        string repoRoot = LocateRepositoryRoot();
        string slnxPath = Path.Combine(repoRoot, "Animusphere.slnx");
        Assert.True(File.Exists(slnxPath), $"Expected Animusphere.slnx at '{slnxPath}'.");

        XDocument slnx = XDocument.Load(slnxPath);
        string[] projectPaths = slnx
            .Descendants("Project")
            .Select(p => (string?)p.Attribute("Path"))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!.Replace('\\', '/'))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();

        string[] expectedProjects =
        [
            "src/Animusphere.Cufsm/Animusphere.Cufsm.csproj",
            "src/Animusphere.Desktop/Animusphere.Desktop.csproj",
            "tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj"
        ];

        Assert.Equal(expectedProjects, projectPaths);

        VerifyProjectMetadata(repoRoot, "src/Animusphere.Cufsm/Animusphere.Cufsm.csproj", "Animusphere.Cufsm", expectedProjectRefs: []);
        VerifyProjectMetadata(repoRoot, "src/Animusphere.Desktop/Animusphere.Desktop.csproj", "Animusphere.Desktop", expectedProjectRefs: ["../Animusphere.Cufsm/Animusphere.Cufsm.csproj"]);
        VerifyProjectMetadata(repoRoot, "tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj", "Animusphere.Cufsm.Tests", expectedProjectRefs: ["../../src/Animusphere.Cufsm/Animusphere.Cufsm.csproj"]);
    }

    [Fact]
    public void RootBuildConfiguration_MustLockDotNet10SdkAndPackageLocks()
    {
        string repoRoot = LocateRepositoryRoot();

        string globalJsonPath = Path.Combine(repoRoot, "global.json");
        Assert.True(File.Exists(globalJsonPath));
        using JsonDocument globalJson = JsonDocument.Parse(File.ReadAllText(globalJsonPath));
        JsonElement sdk = globalJson.RootElement.GetProperty("sdk");
        string sdkVersion = sdk.GetProperty("version").GetString() ?? string.Empty;
        string rollForward = sdk.GetProperty("rollForward").GetString() ?? string.Empty;
        bool allowPrerelease = sdk.GetProperty("allowPrerelease").GetBoolean();

        Assert.StartsWith("10.0.", sdkVersion, StringComparison.Ordinal);
        Assert.True(
            rollForward is "latestFeature" or "latestPatch" or "disable",
            $"global.json rollForward '{rollForward}' must not roll forward across major versions (e.g., into .NET 11).");
        Assert.False(allowPrerelease);

        string propsPath = Path.Combine(repoRoot, "Directory.Build.props");
        Assert.True(File.Exists(propsPath));
        XDocument props = XDocument.Load(propsPath);
        Assert.Equal("net10.0", props.Descendants("TargetFramework").FirstOrDefault()?.Value);
        Assert.Equal("enable", props.Descendants("Nullable").FirstOrDefault()?.Value);
        Assert.Equal("true", props.Descendants("RestorePackagesWithLockFile").FirstOrDefault()?.Value);

        Assert.True(File.Exists(Path.Combine(repoRoot, "src", "Animusphere.Cufsm", "packages.lock.json")));
        Assert.True(File.Exists(Path.Combine(repoRoot, "src", "Animusphere.Desktop", "packages.lock.json")));
        Assert.True(File.Exists(Path.Combine(repoRoot, "tests", "Animusphere.Cufsm.Tests", "packages.lock.json")));
    }

    private static void VerifyProjectMetadata(
        string repoRoot,
        string relativeProjectPath,
        string expectedName,
        string[] expectedProjectRefs)
    {
        string fullPath = Path.Combine(repoRoot, relativeProjectPath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(fullPath), $"Project file missing: {fullPath}");

        XDocument csproj = XDocument.Load(fullPath);
        Assert.Equal(expectedName, csproj.Descendants("AssemblyName").FirstOrDefault()?.Value);
        Assert.Equal(expectedName, csproj.Descendants("RootNamespace").FirstOrDefault()?.Value);

        string[] actualRefs = csproj
            .Descendants("ProjectReference")
            .Select(r => ((string?)r.Attribute("Include") ?? string.Empty).Replace('\\', '/'))
            .OrderBy(r => r, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(expectedProjectRefs, actualRefs);
    }

    private static void CheckConstraints(Type[] arguments, string location, List<string> violations)
    {
        // Walk constraints once where declared. Recursing on T inside IComparable<T> would cycle.
        foreach (Type parameter in arguments.Where(a => a.IsGenericParameter))
            foreach (Type constraint in parameter.GetGenericParameterConstraints())
                CheckType(constraint, location, violations);
    }

    private static void CheckType(Type? type, string location, List<string> violations)
    {
        if (type is null)
        {
            return;
        }

        if (type.IsFunctionPointer)
        {
            CheckType(type.GetFunctionPointerReturnType(), location, violations);
            foreach (Type parameter in type.GetFunctionPointerParameterTypes())
                CheckType(parameter, location, violations);
            return;
        }

        if (!type.HasElementType && !PublicApiAssemblies.Contains(type.Assembly))
            violations.Add($"{location} -> {type.FullName ?? type.Name} ({type.Assembly.GetName().Name})");

        if (type.IsGenericType)
        {
            foreach (Type arg in type.GetGenericArguments())
            {
                CheckType(arg, location, violations);
            }
        }

        if (type.HasElementType)
        {
            CheckType(type.GetElementType(), location, violations);
        }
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
