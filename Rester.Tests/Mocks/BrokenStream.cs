namespace Rester.Mocks;

internal sealed class BrokenStream : MemoryStream
{
    private readonly Exception exception;

    public override bool CanSeek => false;

    public BrokenStream(byte[] data, Exception exception)
        : base(data)
    {
        this.exception = exception;
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var read = await base.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        return read > 0 ? read : throw exception;
    }

    public override async Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
    {
        await base.CopyToAsync(destination, bufferSize, cancellationToken).ConfigureAwait(false);
        throw exception;
    }
}
