namespace Rester.Mocks;

internal sealed class StalledStream : MemoryStream
{
    private readonly TimeSpan delay;

    private bool delayed;

    public override bool CanSeek => false;

    public StalledStream()
        : this([], Timeout.InfiniteTimeSpan)
    {
    }

    public StalledStream(byte[] data, TimeSpan delay)
        : base(data)
    {
        this.delay = delay;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        return await base.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
    }

    public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        await base.CopyToAsync(destination, bufferSize, cancellationToken).ConfigureAwait(false);
    }

    private async Task DelayAsync(CancellationToken cancel)
    {
        if (delayed)
        {
            return;
        }

        await Task.Delay(delay, cancel).ConfigureAwait(false);
        delayed = true;
    }
}
