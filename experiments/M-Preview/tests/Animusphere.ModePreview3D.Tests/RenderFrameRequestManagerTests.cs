using Animusphere.ModePreview3D.Rendering;
using Xunit;

namespace Animusphere.ModePreview3D.Tests;

public sealed class RenderFrameRequestManagerTests
{
    [Fact]
    public void SupersedingRequest_CancelsPreviousTokenAndDropsStaleFrame()
    {
        using var mgr = new RenderFrameRequestManager();
        var (v1, ct1) = mgr.BeginNextRequest();
        Assert.False(ct1.IsCancellationRequested);

        var (v2, ct2) = mgr.BeginNextRequest();
        Assert.True(v2 > v1);
        Assert.True(ct1.IsCancellationRequested);
        Assert.False(ct2.IsCancellationRequested);

        Assert.False(mgr.TryAcceptCompletedFrame(v1));
        Assert.Equal(1, mgr.DroppedFrameCount);

        Assert.True(mgr.TryAcceptCompletedFrame(v2));
        Assert.Equal(v2, mgr.AcceptedVersion);
    }
}
