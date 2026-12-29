namespace Rester.AotTests;

using System.Net;

internal sealed class EchoHandler : HttpMessageHandler
{
    private readonly byte[] content;

    public byte[] Body { get; private set; } = [];

    public string Header { get; private set; } = string.Empty;

    public EchoHandler(byte[] content)
    {
        this.content = content;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is not null)
        {
            Body = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }

        if (request.Headers.TryGetValues("X-Value", out var values))
        {
            Header = String.Join(',', values);
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(content)
        };
    }
}
