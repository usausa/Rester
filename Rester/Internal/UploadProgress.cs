namespace Rester.Internal;

internal sealed class UploadProgress
{
    private readonly Action<long, long> callback;

    private readonly long offset;

    private readonly long total;

    public UploadProgress(Action<long, long> callback, long offset, long total)
    {
        this.callback = callback;
        this.offset = offset;
        this.total = total;
    }

    public void Report(long processed) => callback(offset + processed, total);
}
