using System.Security.Cryptography;
using Xunit;

namespace Animusphere.Cufsm.Tests.N;

public sealed class ManifestTests
{
    [Fact]
    public void CandidateManifestIsTheIndependentlyReviewedRevision()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "Animusphere.slnx")))
            directory = directory.Parent;
        Assert.NotNull(directory);
        using var input = File.OpenRead(Path.Combine(directory.FullName, "benchmarks", "fixtures", "manifest.json"));
        Assert.Equal("ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94",
            Convert.ToHexStringLower(SHA256.HashData(input)));
    }
}
