namespace Rester;

using System.Net;
using System.Net.Http.Headers;
using System.Text;

public sealed class HeaderTests
{
    //--------------------------------------------------------------------------------
    // Test
    //--------------------------------------------------------------------------------

    private static readonly string[] MultiValues = ["v1", "v2"];

    private static RestConfig MakeConfig() => new RestConfig().UseJsonSerializer();

    [Fact]
    public async Task RequestHeaderAddedToRequestHeaders()
    {
        // Arrange
        string? captured = null;
        using var handler = new TrackingHandler(req =>
        {
            captured = req.Headers.TryGetValues("X-Custom", out var values) ? String.Join(",", values) : null;
            return new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", "abc" }
        };

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("abc", captured);
    }

    [Fact]
    public async Task MultiValueHeaderAddedToRequestHeaders()
    {
        // Arrange
        string? captured = null;
        using var handler = new TrackingHandler(req =>
        {
            captured = req.Headers.TryGetValues("X-Custom", out var values) ? String.Join(",", values) : null;
            return new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", MultiValues }
        };

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("v1,v2", captured);
    }

    [Fact]
    public async Task ObjectEnumerableHeaderAddedToRequestHeaders()
    {
        // Arrange
        string? captured = null;
        using var handler = new TrackingHandler(req =>
        {
            captured = req.Headers.TryGetValues("X-Custom", out var values) ? String.Join(",", values) : null;
            return new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", new object[] { 1, 2 } }
        };

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("1,2", captured);
    }

    public static TheoryData<object, string[]> SequencesWithNull => new()
    {
        { (string?[])["v1", null, "v3"], ["v1", string.Empty, "v3"] },
        { (object?[])["v1", null, 3], ["v1", string.Empty, "3"] },
        { (int?[])[1, null, 3], ["1", string.Empty, "3"] }
    };

    [Theory]
    [MemberData(nameof(SequencesWithNull))]
    public async Task NullInSequenceHeaderSentAsEmpty(object value, string[] expected)
    {
        // Arrange
        string[]? captured = null;
        using var handler = new TrackingHandler(req =>
        {
            captured = req.Headers.GetValues("X-Custom").ToArray();
            return new TrackingResponse(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", value }
        };

        // Act
        var response = await client.SendAsync(HttpMethod.Get, "/test", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(expected, captured);
    }

    [Fact]
    public async Task EmptySequenceHeaderNotSent()
    {
        // Arrange
        var sent = true;
        using var handler = new TrackingHandler(req =>
        {
            sent = req.Headers.Contains("X-Custom");
            return new TrackingResponse(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", Array.Empty<string>() }
        };

        // Act
        var response = await client.SendAsync(HttpMethod.Get, "/test", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.False(sent);
    }

    [Fact]
    public async Task ContentHeaderRoutedToContentHeaders()
    {
        // Arrange
        string? captured = null;
        using var handler = new TrackingHandler(req =>
        {
            captured = req.Content?.Headers.ContentLanguage.FirstOrDefault();
            return new TrackingResponse(HttpStatusCode.OK, null, "text/plain");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "Content-Language", "ja" }
        };

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, headers, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("ja", captured);
    }

    [Fact]
    public async Task ContentHeaderWithoutContentUnknown()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ => new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}"));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "Content-Language", "ja" }
        };

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.IsType<ArgumentException>(response.InnerException);
    }

    [Fact]
    public async Task NullHeaderValueUnknown()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ => new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}"));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", null! }
        };

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.IsType<ArgumentException>(response.InnerException);
    }

    [Fact]
    public async Task InvalidHeaderNameUnknown()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ => new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}"));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var headers = new Dictionary<string, object>
        {
            { "bad name", "value" }
        };

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.IsType<ArgumentException>(response.InnerException);
    }
    //--------------------------------------------------------------------------------
    // Response headers
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task ResponseHeadersAvailableOnSuccess()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ =>
        {
            var response = new TrackingResponse(HttpStatusCode.OK, "{\"code\":\"1\"}");
            response.Headers.Add("X-Custom", "abc");
            return response;
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/single/1", cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.NotNull(handler.LastResponse);
        Assert.True(handler.LastResponse.WasDisposed);
        Assert.NotNull(response.Headers);
        Assert.Equal("abc", response.Headers.GetValues("X-Custom").First());
    }

    [Fact]
    public async Task ResponseHeadersAvailableOnHttpError()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ =>
        {
            var response = new TrackingResponse(HttpStatusCode.Conflict, "{\"error\":\"conflict\"}");
            response.Headers.Location = new Uri("http://localhost/single/1");
            return response;
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.HttpError, response.RestResult);
        Assert.Equal(new Uri("http://localhost/single/1"), response.Headers?.Location);
    }

    [Fact]
    public async Task ResponseHeadersAvailableOnSerializeError()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ =>
        {
            var response = new TrackingResponse(HttpStatusCode.OK, "{invalid");
            response.Headers.Add("X-Custom", "abc");
            return response;
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/broken", cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.SerializeError, response.RestResult);
        Assert.Equal("abc", response.Headers?.GetValues("X-Custom").First());
    }

    [Fact]
    public async Task ResponseHeadersNullWithoutResponse()
    {
        // Arrange
        using var client = new HttpClient();
        client.BaseAddress = new Uri("http://127.0.0.1:1/");
        var config = MakeConfig();

        // Act
        var response = await client.GetAsync<SingleResponse>(config, "/nonexistent", cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.RequestError, response.RestResult);
        Assert.Null(response.Headers);
        Assert.Null(response.ContentHeaders);
    }

    //--------------------------------------------------------------------------------
    // Response content headers
    //--------------------------------------------------------------------------------

    public static TheoryData<string, HttpStatusCode, RestResult> ContentHeaderMethods => new()
    {
        { "Get", HttpStatusCode.OK, RestResult.Success },
        { "Get", HttpStatusCode.Conflict, RestResult.HttpError },
        { "GetTypeInfo", HttpStatusCode.OK, RestResult.Success },
        { "GetTypeInfo", HttpStatusCode.Conflict, RestResult.HttpError },
        { "Post", HttpStatusCode.OK, RestResult.Success },
        { "Post", HttpStatusCode.Conflict, RestResult.HttpError },
        { "PostResponse", HttpStatusCode.OK, RestResult.Success },
        { "PostResponse", HttpStatusCode.Conflict, RestResult.HttpError },
        { "PostTypeInfo", HttpStatusCode.OK, RestResult.Success },
        { "PostResponseTypeInfo", HttpStatusCode.OK, RestResult.Success },
        { "PostResponseTypeInfo", HttpStatusCode.Conflict, RestResult.HttpError },
        { "Send", HttpStatusCode.OK, RestResult.Success },
        { "Download", HttpStatusCode.OK, RestResult.Success },
        { "Download", HttpStatusCode.Conflict, RestResult.HttpError },
        { "Upload", HttpStatusCode.OK, RestResult.Success },
        { "Upload", HttpStatusCode.Conflict, RestResult.HttpError },
        { "MultipartUpload", HttpStatusCode.OK, RestResult.Success },
        { "MultipartUpload", HttpStatusCode.Conflict, RestResult.HttpError }
    };

    private static async Task<IRestResponse> SendAsync(HttpClient client, string method)
    {
        var config = MakeConfig();
        var cancel = TestContext.Current.CancellationToken;
        return method switch
        {
            "Get" => await client.GetAsync<SingleResponse>(config, "/test", cancel: cancel).ConfigureAwait(true),
            "GetTypeInfo" => await client.GetAsync(config, "/test", TestJsonContext.Default.SingleResponse, cancel: cancel).ConfigureAwait(true),
            "Post" => await client.PostAsync(config, "/test", new PostRequest(), cancel: cancel).ConfigureAwait(true),
            "PostResponse" => await client.PostAsync<SingleResponse>(config, "/test", new PostRequest(), cancel: cancel).ConfigureAwait(true),
            "PostTypeInfo" => await client.PostAsync(config, "/test", new PostRequest(), PostJsonContext.Default.PostRequest, cancel: cancel).ConfigureAwait(true),
            "PostResponseTypeInfo" => await client.PostAsync(config, "/test", new PostRequest(), PostJsonContext.Default.PostRequest, TestJsonContext.Default.SingleResponse, cancel: cancel).ConfigureAwait(true),
            "Send" => await client.SendAsync(HttpMethod.Get, "/test", cancel: cancel).ConfigureAwait(true),
            "Download" => await client.DownloadAsync(config, "/test", Stream.Null, cancel: cancel).ConfigureAwait(true),
            "Upload" => await client.UploadAsync(config, "/test", Stream.Null, cancel: cancel).ConfigureAwait(true),
            _ => await client.MultipartUploadAsync(config, "/test", new List<MultipartUploadEntry>(), cancel: cancel).ConfigureAwait(true)
        };
    }

    [Theory]
    [MemberData(nameof(ContentHeaderMethods))]
    public async Task ResponseContentHeadersAvailable(string method, HttpStatusCode statusCode, RestResult result)
    {
        // Arrange
        using var handler = new TrackingHandler(_ =>
        {
            var response = new TrackingResponse(statusCode, "{\"code\":\"1\"}");
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment") { FileName = "test.dat" };
            return response;
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await SendAsync(client, method).ConfigureAwait(true);

        // Assert
        Assert.Equal(result, response.RestResult);
        Assert.True(handler.LastResponse?.WasDisposed);
        Assert.NotNull(response.ContentHeaders);
        Assert.Equal("application/json", response.ContentHeaders.ContentType?.MediaType);
        Assert.Equal("test.dat", response.ContentHeaders.ContentDisposition?.FileName);
        Assert.Equal(12, response.ContentHeaders.ContentLength);
    }

    [Theory]
    [InlineData(RestResult.Success, "{}", false)]
    [InlineData(RestResult.SerializeError, "{", false)]
    [InlineData(RestResult.RequestError, "{", true)]
    public async Task ResponseContentLengthNullWithoutLength(RestResult result, string body, bool broken)
    {
        // Arrange
        var data = Encoding.UTF8.GetBytes(body);
#pragma warning disable CA2000
        using var handler = new TrackingHandler(_ => new TrackingResponse(HttpStatusCode.OK)
        {
            Content = new StreamContent(broken ? new BrokenStream(data, new IOException("Broken.")) : new StalledStream(data, TimeSpan.Zero))
        });
#pragma warning restore CA2000
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await SendAsync(client, "Get").ConfigureAwait(true);

        // Assert
        Assert.Equal(result, response.RestResult);
        Assert.NotNull(response.ContentHeaders);
        Assert.Null(response.ContentHeaders.ContentLength);
    }
}
