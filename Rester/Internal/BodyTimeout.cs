namespace Rester.Internal;

internal sealed class BodyTimeout : IDisposable
{
    [ThreadStatic]
    private static BodyTimeout? cache;

    private readonly CancellationTokenSource source = new();

    private CancellationTokenRegistration registration;

    public CancellationToken Token => source.Token;

    public static BodyTimeout Start(TimeSpan delay, CancellationToken cancel)
    {
        var timeout = cache ?? new BodyTimeout();
        cache = null;

        timeout.registration = cancel.UnsafeRegister(static state => ((CancellationTokenSource)state!).Cancel(), timeout.source);
        timeout.source.CancelAfter(delay);
        return timeout;
    }

    public void Dispose()
    {
        registration.Dispose();
        registration = default;

        if (source.TryReset())
        {
            cache = this;
        }
        else
        {
            source.Dispose();
        }
    }
}
