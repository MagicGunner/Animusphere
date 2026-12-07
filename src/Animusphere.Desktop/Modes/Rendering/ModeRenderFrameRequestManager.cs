namespace Animusphere.Desktop.Modes.Rendering;

/// <summary>
/// Coordinates superseding render requests: cancels outdated in-flight requests and drops stale frames,
/// including explicit invalidation/clearing when selection or result becomes invalid.
/// </summary>
public sealed class ModeRenderFrameRequestManager : IDisposable
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _activeCts;
    private long _latestVersion;
    private long _acceptedVersion;
    private long _droppedFrameCount;
    private bool _disposed;

    public long LatestVersion => Interlocked.Read(ref _latestVersion);
    public long AcceptedVersion => Interlocked.Read(ref _acceptedVersion);
    public long DroppedFrameCount => Interlocked.Read(ref _droppedFrameCount);

    public (long Version, CancellationToken Token) BeginNextRequest()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            CancelActiveLocked();
            _activeCts = new CancellationTokenSource();
            long version = Interlocked.Increment(ref _latestVersion);
            return (version, _activeCts.Token);
        }
    }

    public void CancelPendingRequests()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            CancelActiveLocked();
            Interlocked.Increment(ref _latestVersion);
        }
    }

    public bool TryAcceptCompletedFrame(long version)
    {
        lock (_gate)
        {
            if (_disposed || version < _latestVersion || version <= _acceptedVersion)
            {
                Interlocked.Increment(ref _droppedFrameCount);
                return false;
            }

            _acceptedVersion = version;
            return true;
        }
    }

    private void CancelActiveLocked()
    {
        if (_activeCts is not null)
        {
            _activeCts.Cancel();
            _activeCts.Dispose();
            _activeCts = null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CancelActiveLocked();
        }
    }
}
