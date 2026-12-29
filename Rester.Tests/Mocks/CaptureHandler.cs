namespace Rester.Mocks;

using System.Net;

internal sealed class CaptureHandler : HttpMessageHandler
{
    private readonly int sendCount;

    private readonly Action<HttpRequestMessage, byte[]>? onSend;

    public List<byte[]> Bodies { get; } = [];

    public List<long?> Lengths { get; } = [];

    public CaptureHandler(int sendCount = 1, Action<HttpRequestMessage, byte[]>? onSend = null)
    {
        this.sendCount = sendCount;
        this.onSend = onSend;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (var i = 0; i < sendCount; i++)
        {
            using var body = new MemoryStream();
            await request.Content!.CopyToAsync(body, cancellationToken).ConfigureAwait(false);
            Bodies.Add(body.ToArray());
            Lengths.Add(request.Content.Headers.ContentLength);
            onSend?.Invoke(request, Bodies[^1]);
        }

        return new HttpResponseMessage(HttpStatusCode.OK);
    }
}
