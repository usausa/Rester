namespace Rester;

using System.IO.Compression;
using System.Text;

[Collection("Server")]
public sealed class UploadTests
{
    //--------------------------------------------------------------------------------
    // Test
    //--------------------------------------------------------------------------------

    private readonly ServerFixture fixture;

    public UploadTests(ServerFixture fixture)
    {
        this.fixture = fixture;
    }

    [Theory]
    [InlineData(CompressOption.None)]
    [InlineData(CompressOption.Gzip)]
    [InlineData(CompressOption.Deflate)]
    public async Task UploadStreamSuccessLengthMatch(CompressOption compress)
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        var data = new byte[1024 * 8];
        for (var i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i % 256);
        }

#pragma warning disable CA2007
        await using var stream = new MemoryStream(data);
#pragma warning restore CA2007
        var progressValues = new List<long>();

        // Act
        var response = await client.UploadAsync(
            config,
            "/upload/test.dat",
            stream,
            compress: compress,
            progress: (p, _) =>
            {
                progressValues.Add(p);
            },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("8192", response.Headers!.GetValues("X-Received-Length").Single());
        Assert.Equal(data.Length, progressValues[^1]);

        // Progress should be monotonically increasing
        for (var i = 1; i < progressValues.Count; i++)
        {
            Assert.True(progressValues[i] >= progressValues[i - 1]);
        }
    }

    [Fact]
    public async Task UploadStreamCallerStreamNotDisposed()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
#pragma warning disable CA2007
        await using var stream = new MemoryStream(new byte[256]);
#pragma warning restore CA2007

        // Act
        var response = await client.UploadAsync(
            config,
            "/upload/test.dat",
            stream,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task MultipartUploadCallerStreamsNotDisposed()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
#pragma warning disable CA2007
        await using var s1 = new MemoryStream(new byte[256]);
        await using var s2 = new MemoryStream(new byte[512]);
#pragma warning restore CA2007

        var entries = new List<MultipartUploadEntry>
        {
            new(s1, "file1", "test1.dat"),
            new(s2, "file2", "test2.dat")
        };

        // Act
        var response = await client.MultipartUploadAsync(
            config,
            "/upload-multipart",
            entries,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.True(s1.CanRead);
        Assert.True(s2.CanRead);
    }

    [Fact]
    public async Task MultipartUploadTwoFilesFieldsDelivered()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        var data1 = new byte[256];
        var data2 = new byte[512];
#pragma warning disable CA2007
        await using var s1 = new MemoryStream(data1);
        await using var s2 = new MemoryStream(data2);
#pragma warning restore CA2007

        var entries = new List<MultipartUploadEntry>
        {
            new(s1, "file1", "test1.dat"),
            new(s2, "file2", "test2.dat")
        };

        var parameters = new Dictionary<string, object>
        {
            { "Code", "123" },
            { "Tag", "abc" },
            { "Extra", "xyz" }
        };

        // Act
        var response = await client.MultipartUploadAsync(
            config,
            "/upload-multipart",
            entries,
            parameters,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
    }

    //--------------------------------------------------------------------------------
    // Position
    //--------------------------------------------------------------------------------

    private static byte[] MakeData(int length) => Enumerable.Range(0, length).Select(static x => (byte)x).ToArray();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task UploadStreamSentFromCurrentPosition(int sendCount)
    {
        // Arrange
        using var handler = new CaptureHandler(sendCount);
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = new RestConfig { TransferBufferSize = 256 };
        var data = MakeData(1000);
#pragma warning disable CA2007
        await using var stream = new MemoryStream(data);
#pragma warning restore CA2007
        stream.Position = 400;
        var progress = new List<(long Processed, long Total)>();

        // Act
        var response = await client.UploadAsync(
            config,
            "/upload",
            stream,
            progress: (p, t) => progress.Add((p, t)),
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(sendCount, handler.Bodies.Count);
        Assert.All(handler.Bodies, x => Assert.Equal(data[400..], x));
        Assert.All(handler.Lengths, static x => Assert.Equal(600, x));
        Assert.Equal(Enumerable.Repeat<(long, long)[]>([(256, 600), (512, 600), (600, 600)], sendCount).SelectMany(static x => x), progress);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task UploadStreamWithoutProgressSentFromCurrentPosition(int sendCount)
    {
        // Arrange
        using var handler = new CaptureHandler(sendCount);
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var data = MakeData(1000);
#pragma warning disable CA2007
        await using var stream = new MemoryStream(data);
#pragma warning restore CA2007
        stream.Position = 400;

        // Act
        var response = await client.UploadAsync(new RestConfig(), "/upload", stream, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(sendCount, handler.Bodies.Count);
        Assert.All(handler.Bodies, x => Assert.Equal(data[400..], x));
        Assert.All(handler.Lengths, static x => Assert.Equal(600, x));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task MultipartUploadSentFromCurrentPosition(int sendCount)
    {
        // Arrange
        using var handler = new CaptureHandler(sendCount);
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var data = MakeData(1000);
#pragma warning disable CA2007
        await using var stream1 = new MemoryStream(data);
        await using var stream2 = new MemoryStream(data);
#pragma warning restore CA2007
        stream1.Position = 900;
        stream2.Position = 700;
        var entries = new List<MultipartUploadEntry>
        {
            new(stream1, "file1", "test1.dat"),
            new(stream2, "file2", "test2.dat")
        };
        var progress = new List<(long Processed, long Total)>();

        // Act
        var response = await client.MultipartUploadAsync(
            new RestConfig(),
            "/upload",
            entries,
            progress: (p, t) => progress.Add((p, t)),
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(sendCount, handler.Bodies.Count);
        Assert.All(handler.Bodies, x => Assert.True(x.AsSpan().IndexOf(data.AsSpan(900)) < x.AsSpan().LastIndexOf(data.AsSpan(700))));
        Assert.All(handler.Bodies, x => Assert.Equal(x.Length, handler.Lengths[0]));
        Assert.Equal(Enumerable.Repeat<(long, long)[]>([(100, 400), (400, 400)], sendCount).SelectMany(static x => x), progress);
    }

    [Fact]
    public async Task MultipartUploadFilenameArgumentsDelivered()
    {
        // Arrange
        string? header = null;
        string? body = null;
        using var handler = new CaptureHandler(onSend: (request, data) =>
        {
            header = request.Headers.GetValues("X-Custom").Single();
            body = Encoding.Latin1.GetString(data);
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var filename = Path.GetTempFileName();
        try
        {
            // Act
            var response = await client.MultipartUploadAsync(
                "/upload",
                "file",
                filename,
                new Dictionary<string, object> { { "Code", "123" } },
                new Dictionary<string, object> { { "X-Custom", "abc" } },
                CompressOption.Gzip,
                cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.Success, response.RestResult);
            Assert.Equal("abc", header);
            Assert.Contains("name=Code\r\n\r\n123\r\n", body, StringComparison.Ordinal);
            Assert.Contains("Content-Encoding: gzip", body, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(filename);
        }
    }

    //--------------------------------------------------------------------------------
    // Compress
    //--------------------------------------------------------------------------------

    private static byte[] Decompress(ReadOnlySpan<byte> data)
    {
        using var source = new MemoryStream(data.ToArray());
        using var stream = new GZipStream(source, CompressionMode.Decompress);
        using var destination = new MemoryStream();
        stream.CopyTo(destination);
        return destination.ToArray();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UploadStreamGzipContentMatch(bool withProgress)
    {
        // Arrange
        string? encoding = null;
        using var handler = new CaptureHandler(onSend: (request, _) => encoding = request.Content!.Headers.ContentEncoding.Single());
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var data = MakeData(1000);
#pragma warning disable CA2007
        await using var stream = new MemoryStream(data);
#pragma warning restore CA2007
        stream.Position = 400;
        var progress = new List<(long Processed, long Total)>();

        // Act
        var response = await client.UploadAsync(
            new RestConfig(),
            "/upload",
            stream,
            compress: CompressOption.Gzip,
            progress: withProgress ? (p, t) => progress.Add((p, t)) : null,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal("gzip", encoding);
        Assert.Null(handler.Lengths[0]);
        Assert.Equal(data[400..], Decompress(handler.Bodies[0]));
        Assert.Equal(withProgress ? [(600, 600)] : [], progress);
    }

    [Fact]
    public async Task MultipartUploadGzipContentMatch()
    {
        // Arrange
        using var handler = new CaptureHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var data = MakeData(1000);
#pragma warning disable CA2007
        await using var stream = new MemoryStream(data);
#pragma warning restore CA2007

        // Act
        var response = await client.MultipartUploadAsync(
            new RestConfig(),
            "/upload",
            stream,
            "file",
            "test.dat",
            compress: CompressOption.Gzip,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Null(handler.Lengths[0]);
        var body = handler.Bodies[0];
        var start = body.AsSpan().IndexOf("\r\n\r\n"u8) + 4;
        var end = body.AsSpan().LastIndexOf("\r\n--"u8);
        Assert.Contains("Content-Encoding: gzip", Encoding.Latin1.GetString(body, 0, start), StringComparison.Ordinal);
        Assert.Equal(data, Decompress(body.AsSpan(start, end - start)));
    }

    //--------------------------------------------------------------------------------
    // Response
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UploadStalledResponseBodyNotRead(bool multipart)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new StalledStream()));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        client.Timeout = TimeSpan.FromSeconds(1);
#pragma warning disable CA2007
        await using var stream = new MemoryStream(MakeData(100));
#pragma warning restore CA2007

        // Act
        var response = multipart
            ? await client.MultipartUploadAsync(new RestConfig(), "/upload", stream, "file", "test.dat", cancel: TestContext.Current.CancellationToken).ConfigureAwait(true)
            : await client.UploadAsync(new RestConfig(), "/upload", stream, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(1024, response.ContentHeaders!.ContentLength);
    }

    //--------------------------------------------------------------------------------
    // Cancel
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(CompressOption.None)]
    [InlineData(CompressOption.Gzip)]
    public async Task UploadStalledSourceCanceledReturnsCancel(CompressOption compress)
    {
        // Arrange
        using var handler = new DrainHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
#pragma warning disable CA2007
        await using var stream = new StalledStream();
#pragma warning restore CA2007

        // Act
        var response = await client.UploadAsync(new RestConfig(), "/upload", stream, compress: compress, cancel: cts.Token)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Cancel, response.RestResult);
    }

    [Fact]
    public async Task UploadStalledSourceCanceledWithoutHandlerToken()
    {
        // Arrange
        using var handler = new NoTokenHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
#pragma warning disable CA2007
        await using var stream = new StalledStream();
#pragma warning restore CA2007

        // Act
        var response = await client.UploadAsync(new RestConfig(), "/upload", stream, cancel: cts.Token)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Cancel, response.RestResult);
    }

    private sealed class NoTokenHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await request.Content!.CopyToAsync(Stream.Null, CancellationToken.None).ConfigureAwait(false);
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        }
    }

    //--------------------------------------------------------------------------------
    // Timeout
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(CompressOption.None)]
    [InlineData(CompressOption.Gzip)]
    public async Task UploadStalledSourceReturnsTimeout(CompressOption compress)
    {
        // Arrange
        using var handler = new DrainHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        client.Timeout = TimeSpan.FromMilliseconds(200);
#pragma warning disable CA2007
        await using var stream = new StalledStream();
#pragma warning restore CA2007

        // Act
        var response = await client.UploadAsync(new RestConfig(), "/upload", stream, compress: compress, cancel: TestContext.Current.CancellationToken)
            .AsTask()
            .WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Timeout, response.RestResult);
    }
}
