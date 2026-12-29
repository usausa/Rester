namespace Rester.Internal;

using System.Runtime.CompilerServices;

internal sealed class DestinationStream : Stream
{
#pragma warning disable CA2213
    private readonly Stream stream;
#pragma warning restore CA2213

    public bool WriteFailed { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public DestinationStream(Stream stream)
    {
        this.stream = stream;
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count)
    {
        WriteFailed = true;
        stream.Write(buffer, offset, count);
        WriteFailed = false;
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        WriteFailed = true;
        var task = stream.WriteAsync(buffer, cancellationToken);
        if (!task.IsCompletedSuccessfully)
        {
            return CompleteAsync(task);
        }

        WriteFailed = false;
        return task;
    }

    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder))]
    private async ValueTask CompleteAsync(ValueTask task)
    {
        await task.ConfigureAwait(false);
        WriteFailed = false;
    }

    public override void Flush()
    {
        WriteFailed = true;
        stream.Flush();
        WriteFailed = false;
    }

    public override Task FlushAsync(CancellationToken cancellationToken)
    {
        WriteFailed = true;
        var task = stream.FlushAsync(cancellationToken);
        if (!task.IsCompletedSuccessfully)
        {
            return CompleteAsync(new ValueTask(task)).AsTask();
        }

        WriteFailed = false;
        return task;
    }
}
