namespace Rester;

using System.IO.Compression;
using System.Text;
using System.Text.Json.Serialization.Metadata;

using Rester.Serializers;

[Collection("Server")]
public sealed class PostTests
{
    //--------------------------------------------------------------------------------
    // Test
    //--------------------------------------------------------------------------------

    private readonly ServerFixture fixture;

    public PostTests(ServerFixture fixture)
    {
        this.fixture = fixture;
    }

    private static RestConfig MakeConfig() => new RestConfig().UseJsonSerializer();

    [Fact]
    public async Task PostSuccess200()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PostNonGeneric400HttpError()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 50 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.HttpError, response.RestResult);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostGeneric400HttpErrorNotSerializeError()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync<PostResponse>(config, "/post", new PostRequest { Value = 50 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.HttpError, response.RestResult);
        Assert.Null(response.Content);
    }

    [Fact]
    public async Task PostTypeInfoGzipSuccess()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();
        var reqTypeInfo = PostJsonContext.Default.PostRequest;

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 150 }, reqTypeInfo, compress: CompressOption.Gzip, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
    }

    [Theory]
    [InlineData(CompressOption.Gzip)]
    [InlineData(CompressOption.Deflate)]
    public async Task PostCompressSuccess(CompressOption compress)
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, compress: compress, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
    }

    [Fact]
    public async Task PostBufferedSuccess200()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();
        config.PostContentStreaming = false;

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
    }

    [Fact]
    public async Task PostStreamingNoContentLength()
    {
        // Arrange
        long? capturedLength = -1;
        using var handler = new TrackingHandler(req =>
        {
            capturedLength = req.Content?.Headers.ContentLength;
            return new TrackingResponse(System.Net.HttpStatusCode.OK, null, "text/plain");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Null(capturedLength);
    }

    [Fact]
    public async Task PostBufferedContentLengthSet()
    {
        // Arrange
        long? capturedLength = null;
        using var handler = new TrackingHandler(req =>
        {
            capturedLength = req.Content?.Headers.ContentLength;
            return new TrackingResponse(System.Net.HttpStatusCode.OK, null, "text/plain");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        config.PostContentStreaming = false;

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.True(capturedLength > 0);
    }

    [Fact]
    public async Task PostBufferedLargePayloadSuccess200()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();
        config.PostContentStreaming = false;
        var parameter = new
        {
            Value = 200,
            Padding = Enumerable.Range(0, 10000).Select(static i => $"value-{i}").ToArray()
        };

        // Act
        var response = await client.PostAsync(config, "/post", parameter, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PostBufferedChunkedSerializerSuccess200()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = MakeConfig();
        config.PostContentStreaming = false;
        config.Serializer = new ChunkedSerializer($"{{\"value\":200,\"padding\":\"{new string('x', 100000)}\"}}");

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
    }

    private sealed class ChunkedSerializer : ISerializer
    {
        private const int ChunkSize = 64;

        private readonly byte[] payload;

        public string ContentType => "application/json";

        public ChunkedSerializer(string payload)
        {
            this.payload = Encoding.UTF8.GetBytes(payload);
        }

        public ValueTask SerializeAsync<T>(Stream stream, T obj, CancellationToken cancel) =>
            WriteChunkedAsync(stream, cancel);

        public ValueTask SerializeAsync<T>(Stream stream, T obj, JsonTypeInfo<T> typeInfo, CancellationToken cancel) =>
            WriteChunkedAsync(stream, cancel);

        public ValueTask<T?> DeserializeAsync<T>(Stream stream, CancellationToken cancel) =>
            throw new NotSupportedException();

        public ValueTask<T?> DeserializeAsync<T>(Stream stream, JsonTypeInfo<T> typeInfo, CancellationToken cancel) =>
            throw new NotSupportedException();

        private async ValueTask WriteChunkedAsync(Stream stream, CancellationToken cancel)
        {
            for (var offset = 0; offset < payload.Length; offset += ChunkSize)
            {
                var size = Math.Min(ChunkSize, payload.Length - offset);
                await stream.WriteAsync(payload.AsMemory(offset, size), cancel).ConfigureAwait(false);
            }
        }
    }

    [Fact]
    public async Task PostStreamingSerializeErrorClassified()
    {
        // Arrange
        using var handler = new DrainHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new BrokenRequest(), cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.SerializeError, response.RestResult);
        Assert.Equal((System.Net.HttpStatusCode)0, response.StatusCode);
        Assert.IsType<InvalidOperationException>(response.InnerException);
    }

    [Fact]
    public async Task PostBufferedSerializeErrorClassified()
    {
        // Arrange
        using var handler = new TrackingHandler(static _ => new TrackingResponse(System.Net.HttpStatusCode.OK, null, "text/plain"));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        config.PostContentStreaming = false;

        // Act
        var response = await client.PostAsync(config, "/post", new BrokenRequest(), cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.SerializeError, response.RestResult);
        Assert.Equal((System.Net.HttpStatusCode)0, response.StatusCode);
        Assert.IsType<InvalidOperationException>(response.InnerException);
    }

    [Fact]
    public async Task PostBufferedCompressedCancelReturnsCancel()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        // ReSharper disable once AccessToDisposedClosure
        using var handler = new DrainHandler(cts.Cancel);
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        config.PostContentStreaming = false;
        var parameter = new { Values = Enumerable.Range(0, 10000).Select(static i => $"value-{i}").ToArray() };

        // Act
        var response = await client.PostAsync(config, "/post", parameter, compress: CompressOption.Gzip, cancel: cts.Token).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Cancel, response.RestResult);
    }

    [Fact]
    public async Task PostStreamingCompressedCancelReturnsCancel()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        // ReSharper disable once AccessToDisposedClosure
        using var handler = new DrainHandler(cts.Cancel);
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        var parameter = new { Values = Enumerable.Range(0, 10000).Select(static i => $"value-{i}").ToArray() };

        // Act
        var response = await client.PostAsync(config, "/post", parameter, compress: CompressOption.Gzip, cancel: cts.Token).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Cancel, response.RestResult);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostGzipContentMatch(bool streaming)
    {
        // Arrange
        using var handler = new CaptureHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();
        config.PostContentStreaming = streaming;

        // Act
        var response = await client.PostAsync(config, "/post", new { Value = 200 }, compress: CompressOption.Gzip, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Null(handler.Lengths[0]);
#pragma warning disable CA2007
        await using var body = new GZipStream(new MemoryStream(handler.Bodies[0]), CompressionMode.Decompress);
#pragma warning restore CA2007
        using var reader = new StreamReader(body);
        Assert.Equal("{\"value\":200}", await reader.ReadToEndAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
    }

    [Fact]
    public async Task PostDeflateContentEncodingSet()
    {
        // Arrange
        string? capturedEncoding = null;
        using var handler = new TrackingHandler(req =>
        {
            capturedEncoding = req.Content?.Headers.ContentEncoding.FirstOrDefault();
            return new TrackingResponse(System.Net.HttpStatusCode.OK, null, "text/plain");
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = MakeConfig();

        // Act
        var response = await client.PostAsync(config, "/post", new PostRequest { Value = 200 }, compress: CompressOption.Deflate, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("deflate", capturedEncoding);
    }
}
