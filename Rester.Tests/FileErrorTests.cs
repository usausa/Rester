namespace Rester;

using System.Net;

public sealed class FileErrorTests
{
    private static async Task<IRestResponse> ExecuteAsync(Func<HttpClient, ValueTask<IRestResponse>> action)
    {
        using var handler = new TrackingHandler(static _ => new TrackingResponse(HttpStatusCode.OK, "{}"));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        return await action(client).ConfigureAwait(true);
    }

    [Fact]
    public async Task DownloadDirectoryMissingUnknown()
    {
        // Arrange
        var filename = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "test.dat");

        // Act
        var response = await ExecuteAsync(x => x.DownloadAsync(new RestConfig(), "/download", filename, cancel: TestContext.Current.CancellationToken)).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.Equal((HttpStatusCode)0, response.StatusCode);
        Assert.IsType<DirectoryNotFoundException>(response.InnerException);
    }

    [Fact]
    public async Task DownloadReplaceFailedUnknown()
    {
        // Arrange
        var directory = Directory.CreateTempSubdirectory("rester_test_");
        try
        {
            var filename = directory.CreateSubdirectory("test.dat").FullName;

            // Act
            var response = await ExecuteAsync(x => x.DownloadAsync(new RestConfig(), "/download", filename, cancel: TestContext.Current.CancellationToken)).ConfigureAwait(true);

            // Assert
            Assert.Equal(RestResult.Unknown, response.RestResult);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.NotNull(response.Headers);
            Assert.NotNull(response.InnerException);
            Assert.Empty(directory.GetFiles());
        }
        finally
        {
            directory.Delete(true);
        }
    }

    [Fact]
    public async Task UploadFileMissingUnknown()
    {
        // Arrange
        var filename = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        // Act
        var response = await ExecuteAsync(x => x.UploadAsync(new RestConfig(), "/upload", filename, cancel: TestContext.Current.CancellationToken)).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.IsType<FileNotFoundException>(response.InnerException);
    }

    [Fact]
    public async Task MultipartUploadFileMissingUnknown()
    {
        // Arrange
        var filename = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

        // Act
        var response = await ExecuteAsync(x => x.MultipartUploadAsync(new RestConfig(), "/upload", "file", filename, cancel: TestContext.Current.CancellationToken)).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.IsType<FileNotFoundException>(response.InnerException);
    }
}
