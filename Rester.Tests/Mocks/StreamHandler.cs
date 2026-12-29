namespace Rester.Mocks;

using System.Net;
using System.Net.Http.Headers;

internal sealed class StreamHandler : HttpMessageHandler
{
    private readonly Func<CancellationToken, ValueTask<Stream>> factory;

    private readonly string contentType;

    public StreamHandler(Func<CancellationToken, ValueTask<Stream>> factory, string contentType = "application/json")
    {
        this.factory = factory;
        this.contentType = contentType;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is not null)
        {
            await request.Content.CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(await factory(cancellationToken).ConfigureAwait(false))
        };
        response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        response.Content.Headers.ContentLength = 1024;
        return response;
    }
}
