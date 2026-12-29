namespace Rester;

using System.Net;
using System.Net.Http.Headers;

[Collection("Server")]
public sealed class DownloadTests
{
    private readonly ServerFixture fixture;

    public DownloadTests(ServerFixture fixture)
    {
        this.fixture = fixture;
    }

    [Fact]
    public async Task DownloadStreamSuccessBytesMatch()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
#pragma warning disable CA2007
        await using var ms = new MemoryStream();
#pragma warning restore CA2007
        long lastProcessed = 0, lastTotal = 0;

        // Act
        var response = await client.DownloadAsync(
            config,
            "/download",
            ms,
            progress: (p, t) =>
            {
                lastProcessed = p;
                lastTotal = t;
            },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(64 * 1024, ms.Length);
        Assert.Equal(lastTotal, lastProcessed);
    }

    [Fact]
    public async Task DownloadNoLengthWithLengthResolverProgressHasTotal()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        config.LengthResolver = static ctx =>
        {
            var val = ctx.GetValues("X-OriginalLength").FirstOrDefault();
            return Int64.TryParse(val, out var len) ? len : null;
        };
#pragma warning disable CA2007
        await using var ms = new MemoryStream();
#pragma warning restore CA2007
        long capturedTotal = 0;

        // Act
        var response = await client.DownloadAsync(
            config,
            "/download-no-length",
            ms,
            progress: (_, t) => { capturedTotal = t; },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(64 * 1024, capturedTotal);
    }

    [Fact]
    public async Task DownloadLengthResolverHeaderMissingSuccess()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        config.LengthResolver = static ctx =>
        {
            var val = ctx.GetValues("X-Missing").FirstOrDefault();
            return Int64.TryParse(val, out var len) ? len : null;
        };
#pragma warning disable CA2007
        await using var ms = new MemoryStream();
#pragma warning restore CA2007
        long capturedTotal = 0;

        // Act
        var response = await client.DownloadAsync(
            config,
            "/download-no-length",
            ms,
            progress: (_, t) => { capturedTotal = t; },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(64 * 1024, ms.Length);
        Assert.Equal(0, capturedTotal);
    }

    [Fact]
    public async Task DownloadLengthResolverContentHeaderProgressHasTotal()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        config.LengthResolver = static ctx =>
        {
            var val = ctx.GetValues("Content-Range").FirstOrDefault();
            return ContentRangeHeaderValue.TryParse(val, out var range) ? range.Length : null;
        };
#pragma warning disable CA2007
        await using var ms = new MemoryStream();
#pragma warning restore CA2007
        long capturedTotal = 0;

        // Act
        var response = await client.DownloadAsync(
            config,
            "/download-no-length",
            ms,
            progress: (_, t) => { capturedTotal = t; },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(64 * 1024, ms.Length);
        Assert.Equal(64 * 1024, capturedTotal);
    }

    [Fact]
    public async Task DownloadNoLengthNoResolverSuccess()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
#pragma warning disable CA2007
        await using var ms = new MemoryStream();
#pragma warning restore CA2007

        // Act
        var response = await client.DownloadAsync(
            config,
            "/download-no-length",
            ms,
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(64 * 1024, ms.Length);
    }

    [Fact]
    public async Task DownloadWithProgressKnownSizeFlushed()
    {
        // Arrange
        var data = new byte[256];
        using var handler = new TrackingHandler(_ => new TrackingResponse(HttpStatusCode.OK, null, "application/octet-stream")
        {
            Content = new ByteArrayContent(data)
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var config = new RestConfig().UseJsonSerializer();
#pragma warning disable CA2007
        await using var stream = new FlushObservableStream();
#pragma warning restore CA2007

        // Act
        var response = await client.DownloadAsync(
            config,
            "/download",
            stream,
            progress: (_, _) => { },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(256, stream.Length);
        Assert.True(stream.FlushCount > 0);
    }

    [Fact]
    public async Task DownloadFilenameSuccessFileCreated()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        var tmpFile = Path.Combine(Path.GetTempPath(), $"rester_test_{Guid.NewGuid():N}.dat");
        try
        {
            // Act
            var response = await client.DownloadAsync(
                config,
                "/download",
                tmpFile,
                cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.Success, response.RestResult);
            Assert.True(File.Exists(tmpFile));
            var info = new FileInfo(tmpFile);
            Assert.Equal(64 * 1024, info.Length);
        }
        finally
        {
            if (File.Exists(tmpFile))
            {
                File.Delete(tmpFile);
            }
        }
    }

    [Fact]
    public async Task DownloadFilenameHttpErrorFileNotLeft()
    {
        // Arrange
        var client = fixture.CreateClient();
        var config = new RestConfig().UseJsonSerializer();
        var tmpFile = Path.Combine(Path.GetTempPath(), $"rester_test_{Guid.NewGuid():N}.dat");
        try
        {
            // Act
            var response = await client.DownloadAsync(
                config,
                "/nonexistent-404",
                tmpFile,
                cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.HttpError, response.RestResult);
            Assert.False(File.Exists(tmpFile));
        }
        finally
        {
            if (File.Exists(tmpFile))
            {
                File.Delete(tmpFile);
            }
        }
    }

    //--------------------------------------------------------------------------------
    // Existing file
    //--------------------------------------------------------------------------------

    [Fact]
    public async Task DownloadFilenameSuccessExistingFileReplaced()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("rester_test_");
        try
        {
            var filename = Path.Combine(directory.FullName, "test.dat");
            await File.WriteAllBytesAsync(filename, new byte[128 * 1024], TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Act
            var response = await fixture.CreateClient().DownloadAsync(new RestConfig(), "/download", filename, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.Success, response.RestResult);
            Assert.Equal(
                Enumerable.Range(0, 64 * 1024).Select(static x => (byte)x),
                await File.ReadAllBytesAsync(filename, TestContext.Current.CancellationToken).ConfigureAwait(true));
            Assert.Equal([filename], Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task DownloadFilenameHttpErrorExistingFileKept()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("rester_test_");
        try
        {
            var filename = Path.Combine(directory.FullName, "test.dat");
            await File.WriteAllTextAsync(filename, "old", TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Act
            var response = await fixture.CreateClient().DownloadAsync(new RestConfig(), "/nonexistent-404", filename, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.HttpError, response.RestResult);
            Assert.Equal("old", await File.ReadAllTextAsync(filename, TestContext.Current.CancellationToken).ConfigureAwait(true));
            Assert.Equal([filename], Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadFilenameBrokenBodyExistingFileKept(bool withProgress)
    {
        // Arrange
#pragma warning disable CA2000
        using var handler = new TrackingHandler(static _ => new TrackingResponse(HttpStatusCode.OK)
        {
            Content = new StreamContent(new BrokenStream(new byte[256], new IOException("Broken.")))
            {
                Headers = { ContentLength = 512 }
            }
        });
#pragma warning restore CA2000
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var directory = Directory.CreateTempSubdirectory("rester_test_");
        try
        {
            var filename = Path.Combine(directory.FullName, "test.dat");
            await File.WriteAllTextAsync(filename, "old", TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Act
            var response = await client.DownloadAsync(
                new RestConfig(),
                "/download",
                filename,
                progress: withProgress ? static (_, _) => { } : null,
                cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Assert
            Assert.False(response.IsSuccess());
            Assert.Equal("old", await File.ReadAllTextAsync(filename, TestContext.Current.CancellationToken).ConfigureAwait(true));
            Assert.Equal([filename], Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadFilenameCanceledExistingFileKept(bool withProgress)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new StalledStream()));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var directory = Directory.CreateTempSubdirectory("rester_test_");
        try
        {
            var filename = Path.Combine(directory.FullName, "test.dat");
            await File.WriteAllTextAsync(filename, "old", TestContext.Current.CancellationToken).ConfigureAwait(true);

            // Act
            var response = await client.DownloadAsync(
                    new RestConfig(),
                    "/download",
                    filename,
                    progress: withProgress ? static (_, _) => { } : null,
                    cancel: cts.Token)
                .AsTask()
                .WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
                .ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.Cancel, response.RestResult);
            Assert.Equal("old", await File.ReadAllTextAsync(filename, TestContext.Current.CancellationToken).ConfigureAwait(true));
            Assert.Equal([filename], Directory.GetFiles(directory.FullName));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
