using Animusphere.ModePreview3D.Controls;
using Animusphere.ModePreview3D.Rendering;
using Xunit;

namespace Animusphere.ModePreview3D.Tests;

public sealed class ExportCollisionAndViewportClearTests
{
    private static readonly byte[] MinimalValidPngBytes = BuildMinimalValidPng();

    [Fact]
    public void SameSecondConsecutiveExports_AllocateDistinctFilesWithoutOverwrite()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"animusphere-m-export-{Guid.NewGuid():N}");
        try
        {
            var fixedStamp = new DateTimeOffset(2026, 12, 6, 23, 30, 45, TimeSpan.FromHours(8));
            var reservedPaths = new List<string>();

            for (int i = 0; i < 5; i++)
            {
                string path = PngExportPathAllocator.ReserveUniquePngPath(tempDir, "m-preview-viewport", fixedStamp);
                int copyIndex = i;
                PngExportPathAllocator.CommitPngToReservedPath(path, tmp =>
                {
                    // Write distinct trailing comment byte after minimal valid PNG header+payload
                    var bytes = new byte[MinimalValidPngBytes.Length + 1];
                    Buffer.BlockCopy(MinimalValidPngBytes, 0, bytes, 0, MinimalValidPngBytes.Length);
                    bytes[^1] = (byte)copyIndex;
                    File.WriteAllBytes(tmp, bytes);
                });
                reservedPaths.Add(path);
            }

            Assert.Equal(5, reservedPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.EndsWith("m-preview-viewport-20261206-233045.png", reservedPaths[0], StringComparison.Ordinal);
            Assert.EndsWith("m-preview-viewport-20261206-233045-01.png", reservedPaths[1], StringComparison.Ordinal);
            Assert.EndsWith("m-preview-viewport-20261206-233045-02.png", reservedPaths[2], StringComparison.Ordinal);
            Assert.EndsWith("m-preview-viewport-20261206-233045-03.png", reservedPaths[3], StringComparison.Ordinal);
            Assert.EndsWith("m-preview-viewport-20261206-233045-04.png", reservedPaths[4], StringComparison.Ordinal);

            for (int i = 0; i < 5; i++)
            {
                byte[] content = File.ReadAllBytes(reservedPaths[i]);
                Assert.Equal((byte)i, content[^1]);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void SameSecondConcurrentExports_NeverCollide()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"animusphere-m-concurrent-{Guid.NewGuid():N}");
        try
        {
            var fixedStamp = new DateTimeOffset(2026, 12, 6, 23, 30, 46, TimeSpan.FromHours(8));
            var paths = new string[8];

            Parallel.For(0, paths.Length, i =>
            {
                string path = PngExportPathAllocator.ReserveUniquePngPath(tempDir, "m-preview-window", fixedStamp);
                PngExportPathAllocator.CommitPngToReservedPath(path, tmp => File.WriteAllBytes(tmp, MinimalValidPngBytes));
                paths[i] = path;
            });

            Assert.Equal(paths.Length, paths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(paths, p => Assert.True(File.Exists(p) && new FileInfo(p).Length == MinimalValidPngBytes.Length));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void FailedExportCommit_CleansUpReservedAndTempFiles()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"animusphere-m-fail-{Guid.NewGuid():N}");
        try
        {
            string reserved = PngExportPathAllocator.ReserveUniquePngPath(tempDir, "m-preview-viewport");
            Assert.Throws<InvalidDataException>(() =>
                PngExportPathAllocator.CommitPngToReservedPath(reserved, tmp => File.WriteAllBytes(tmp, [1, 2, 3, 4])));

            Assert.False(File.Exists(reserved));
            Assert.Empty(Directory.GetFiles(tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void RequestManager_CancelPendingRequests_DropsOldVersion()
    {
        using var mgr = new RenderFrameRequestManager();
        var (v1, ct1) = mgr.BeginNextRequest();
        Assert.False(ct1.IsCancellationRequested);

        mgr.CancelPendingRequests();
        Assert.True(ct1.IsCancellationRequested);
        Assert.False(mgr.TryAcceptCompletedFrame(v1));
        Assert.Equal(1, mgr.DroppedFrameCount);
    }

    [Fact]
    public void Viewport_ClearScene_ResetsSceneAndStatsCleanly()
    {
        using var viewport = new BucklingModeViewport3D();
        viewport.ClearScene();
        Assert.Null(viewport.CurrentScene);
        Assert.False(viewport.LastPickResult.Hit);
    }

    private static byte[] BuildMinimalValidPng()
    {
        var pixels = new uint[4];
        Array.Fill(pixels, FrameBuffers.PackBgra(32, 64, 96));
        return PngWriter.EncodeBgra(pixels, 2, 2);
    }
}
