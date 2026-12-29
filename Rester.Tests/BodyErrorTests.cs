namespace Rester;

using System.Net;

public sealed class BodyErrorTests
{
    public static TheoryData<string> JsonMethods => ["Get", "GetTypeInfo", "Post", "PostTypeInfo"];

    public static TheoryData<string, bool> JsonErrors => new MatrixTheoryData<string, bool>(["Get", "GetTypeInfo", "Post", "PostTypeInfo"], [true, false]);

    private static async Task<IRestResponse> SendAsync(HttpClient client, string method)
    {
        var config = new RestConfig();
        var cancel = TestContext.Current.CancellationToken;
        return method switch
        {
            "Get" => await client.GetAsync<SingleResponse>(config, "/test", cancel: cancel).ConfigureAwait(true),
            "GetTypeInfo" => await client.GetAsync(config, "/test", TestJsonContext.Default.SingleResponse, cancel: cancel).ConfigureAwait(true),
            "Post" => await client.PostAsync<PostResponse>(config, "/test", new PostRequest(), cancel: cancel).ConfigureAwait(true),
            _ => await client.PostAsync(config, "/test", new PostRequest(), PostJsonContext.Default.PostRequest, TestJsonContext.Default.PostResponse, cancel: cancel).ConfigureAwait(true)
        };
    }

    [Theory]
    [MemberData(nameof(JsonErrors))]
    public async Task JsonReceiveErrorReturnsRequestError(string method, bool io)
    {
        // Arrange
        Exception exception = io ? new HttpIOException(HttpRequestError.ResponseEnded) : new HttpRequestException("Aborted.");
        using var handler = new StreamHandler(_ => ValueTask.FromResult<Stream>(new BrokenStream("{"u8.ToArray(), exception)));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await SendAsync(client, method).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.RequestError, response.RestResult);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers);
        Assert.Same(exception, response.InnerException);
    }

    [Theory]
    [MemberData(nameof(JsonMethods))]
    public async Task JsonBrokenBodyReturnsSerializeError(string method)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new MemoryStream("{"u8.ToArray())));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await SendAsync(client, method).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.SerializeError, response.RestResult);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task DownloadReceiveErrorReturnsRequestError(bool withProgress, bool yield)
    {
        // Arrange
        var exception = new HttpIOException(HttpRequestError.ResponseEnded);
        using var handler = new StreamHandler(_ => ValueTask.FromResult<Stream>(new BrokenStream(new byte[256], exception)));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
#pragma warning disable CA2007
        await using var stream = yield ? new YieldWriteStream() : new MemoryStream();
#pragma warning restore CA2007

        // Act
        var response = await client.DownloadAsync(
            new RestConfig(),
            "/test",
            stream,
            progress: withProgress ? static (_, _) => { } : null,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.RequestError, response.RestResult);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers);
        Assert.Same(exception, response.InnerException);
        Assert.Equal(256, stream.Length);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(true, true, true)]
    public async Task DownloadWriteErrorReturnsUnknown(bool withProgress, bool failOnFlush, bool yield)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new MemoryStream(new byte[256])));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
#pragma warning disable CA2007
        await using var stream = new BrokenWriteStream(failOnFlush, yield);
#pragma warning restore CA2007

        // Act
        var response = await client.DownloadAsync(
            new RestConfig(),
            "/test",
            stream,
            progress: withProgress ? static (_, _) => { } : null,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.Equal("Disk full.", response.InnerException?.Message);
    }
}
