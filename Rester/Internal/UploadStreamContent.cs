namespace Rester.Internal;

using System.Buffers;
using System.IO.Compression;
using System.Net;
using System.Net.Http;

internal sealed class UploadStreamContent : HttpContent
{
    // The source stream is owned by the caller and must not be disposed by this content.
#pragma warning disable CA2213
    private readonly Stream source;
#pragma warning restore CA2213

    private readonly int bufferSize;

    private readonly CompressOption compress;

    private readonly UploadProgress? progress;

    private readonly long start;

    private readonly CancellationToken cancel;

    public UploadStreamContent(Stream source, int bufferSize, CompressOption compress, UploadProgress? progress, CancellationToken cancel)
    {
        this.source = source;
        this.bufferSize = bufferSize;
        this.compress = compress;
        this.progress = progress;
        this.cancel = cancel;

        if (source.CanSeek)
        {
            start = source.Position;
        }

        if (compress != CompressOption.None)
        {
            Headers.ContentEncoding.Add(compress.ToContentEncoding());
        }
    }

    protected override bool TryComputeLength(out long length)
    {
        if ((compress == CompressOption.None) && source.CanSeek)
        {
            length = source.Length - start;
            return true;
        }

        length = 0;
        return false;
    }

    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
        SerializeToStreamAsync(stream, context, cancel);

    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
    {
        var token = cancellationToken.CanBeCanceled ? cancellationToken : cancel;

        if (source.CanSeek)
        {
            source.Position = start;
        }

        if (compress == CompressOption.None)
        {
            await CopyAsync(stream, token).ConfigureAwait(false);
            return;
        }

#pragma warning disable CA2007
        await using var compressedStream = compress == CompressOption.Gzip
            ? (Stream)new GZipStream(stream, CompressionMode.Compress, true)
            : new ZLibStream(stream, CompressionMode.Compress, true);
#pragma warning restore CA2007
        await CopyAsync(compressedStream, token).ConfigureAwait(false);
    }

    private Task CopyAsync(Stream destination, CancellationToken token) =>
        progress is null ? source.CopyToAsync(destination, bufferSize, token) : CopyAsync(destination, progress, token);

    private async Task CopyAsync(Stream destination, UploadProgress reporter, CancellationToken token)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            var processed = 0L;
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(0, bufferSize), token).ConfigureAwait(false)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                processed += read;
                reporter.Report(processed);
            }

            await destination.FlushAsync(token).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
