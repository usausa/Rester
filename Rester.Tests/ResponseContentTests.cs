namespace Rester;

using System.Net;
using System.Net.Http.Headers;

public sealed class ResponseContentTests
{
    public static TheoryData<string> Methods => ["Get", "GetTypeInfo", "Post", "PostTypeInfo"];

    public static TheoryData<string, HttpStatusCode, string?> EmptyResponses => new MatrixTheoryData<string, HttpStatusCode, string?>(
        ["Get", "GetTypeInfo", "Post", "PostTypeInfo"],
        [HttpStatusCode.OK, HttpStatusCode.NoContent],
        ["application/json", null]);

    private static async Task<IRestResponse<SingleResponse>> SendAsync(string method, RestConfig config, HttpStatusCode statusCode, HttpContent content)
    {
        using var handler = new TrackingHandler(_ => new TrackingResponse(statusCode) { Content = content });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var cancel = TestContext.Current.CancellationToken;
        return method switch
        {
            "Get" => await client.GetAsync<SingleResponse>(config, "/test", cancel: cancel).ConfigureAwait(true),
            "GetTypeInfo" => await client.GetAsync(config, "/test", TestJsonContext.Default.SingleResponse, cancel: cancel).ConfigureAwait(true),
            "Post" => await client.PostAsync<SingleResponse>(config, "/test", new PostRequest(), cancel: cancel).ConfigureAwait(true),
            _ => await client.PostAsync(config, "/test", new PostRequest(), PostJsonContext.Default.PostRequest, TestJsonContext.Default.SingleResponse, cancel: cancel).ConfigureAwait(true)
        };
    }

    private static ByteArrayContent MakeContent(ReadOnlySpan<byte> body, string? contentType)
    {
        var content = new ByteArrayContent(body.ToArray());
        content.Headers.ContentType = contentType is null ? null : new MediaTypeHeaderValue(contentType);
        return content;
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task HtmlBodyReturnsSerializeError(string method)
    {
        // Arrange
        using var content = MakeContent("<html></html>"u8, "text/html");

        // Act
        var response = await SendAsync(method, new RestConfig(), HttpStatusCode.OK, content).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.SerializeError, response.RestResult);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.InnerException);
        Assert.Null(response.Content);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task JsonBodyWithoutContentTypeReturnsContent(string method)
    {
        // Arrange
        using var content = MakeContent("{\"code\":\"1\"}"u8, null);

        // Act
        var response = await SendAsync(method, new RestConfig(), HttpStatusCode.OK, content).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("1", response.Content?.Code);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task CustomSerializerBodyReturnsContent(string method)
    {
        // Arrange
        var value = new SingleResponse();
        using var content = MakeContent("fixed"u8, "application/x-fixed");

        // Act
        var response = await SendAsync(method, new RestConfig { Serializer = new FixedSerializer(value) }, HttpStatusCode.OK, content).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Same(value, response.Content);
    }

    [Theory]
    [MemberData(nameof(EmptyResponses))]
    public async Task EmptyBodyReturnsSuccess(string method, HttpStatusCode statusCode, string? contentType)
    {
        // Arrange
        using var content = MakeContent([], contentType);

        // Act
        var response = await SendAsync(method, new RestConfig(), statusCode, content).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(statusCode, response.StatusCode);
        Assert.Null(response.Content);
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.ResetContent)]
    public async Task NoContentWithoutLengthReturnsSuccess(HttpStatusCode statusCode)
    {
        // Arrange
#pragma warning disable CA2000
        using var content = new StreamContent(new StalledStream([], TimeSpan.Zero));
#pragma warning restore CA2000

        // Act
        var response = await SendAsync("Get", new RestConfig(), statusCode, content).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Null(response.Content);
    }
}
