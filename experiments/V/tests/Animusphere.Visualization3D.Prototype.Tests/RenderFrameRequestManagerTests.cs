using Animusphere.Visualization3D.Prototype.Rendering;
using Xunit;

namespace Animusphere.Visualization3D.Prototype.Tests;

public sealed class RenderFrameRequestManagerTests
{
    [Fact]
    public void BeginNextRequest_CancelsPriorRequestAndDropsStaleFrames()
    {
        using var manager = new RenderFrameRequestManager();

        var (v1, ct1) = manager.BeginNextRequest();
        Assert.False(ct1.IsCancellationRequested);

        var (v2, ct2) = manager.BeginNextRequest();
        Assert.True(ct1.IsCancellationRequested);
        Assert.False(ct2.IsCancellationRequested);
        Assert.True(v2 > v1);

        // Stale frame v1 must be dropped
        Assert.False(manager.TryAcceptCompletedFrame(v1));
        Assert.Equal(1, manager.DroppedFrameCount);

        // Current frame v2 must be accepted
        Assert.True(manager.TryAcceptCompletedFrame(v2));
        Assert.Equal(v2, manager.AcceptedVersion);

        // Duplicate acceptance of v2 must also be rejected
        Assert.False(manager.TryAcceptCompletedFrame(v2));
        Assert.Equal(2, manager.DroppedFrameCount);
    }
}
