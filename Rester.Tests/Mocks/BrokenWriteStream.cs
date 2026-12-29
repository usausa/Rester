namespace Rester.Mocks;

internal sealed class BrokenWriteStream : MemoryStream
{
    private readonly bool failOnFlush;

    private readonly bool yield;

    public BrokenWriteStream(bool failOnFlush, bool yield)
    {
        this.failOnFlush = failOnFlush;
        this.yield = yield;
    }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (yield)
        {
            await Task.Yield();
        }

        if (!failOnFlush)
        {
            throw new IOException("Disk full.");
        }

        await base.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
    }

    public override async Task FlushAsync(CancellationToken cancellationToken)
    {
        if (yield)
        {
            await Task.Yield();
        }

        throw new IOException("Disk full.");
    }
}
