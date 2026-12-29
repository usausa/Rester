namespace Rester;

using System.Net;

public sealed class BodyTimeoutTests
{
    public static TheoryData<string> Methods => ["Get", "GetTypeInfo", "Post", "PostTypeInfo", "Download", "DownloadProgress"];

    private static async Task<IRestResponse> SendAsync(HttpClient client, string method, CancellationToken cancel)
    {
        var config = new RestConfig();
        return method switch
        {
            "Get" => await client.GetAsync<SingleResponse>(config, "/test", cancel: cancel).ConfigureAwait(true),
            "GetTypeInfo" => await client.GetAsync(config, "/test", TestJsonContext.Default.SingleResponse, cancel: cancel).ConfigureAwait(true),
            "Post" => await client.PostAsync<PostResponse>(config, "/test", new PostRequest(), cancel: cancel).ConfigureAwait(true),
            "PostTypeInfo" => await client.PostAsync(config, "/test", new PostRequest(), PostJsonContext.Default.PostRequest, TestJsonContext.Default.PostResponse, cancel: cancel).ConfigureAwait(true),
            "Download" => await client.DownloadAsync(config, "/test", Stream.Null, cancel: cancel).ConfigureAwait(true),
            _ => await client.DownloadAsync(config, "/test", Stream.Null, progress: static (_, _) => { }, cancel: cancel).ConfigureAwait(true)
        };
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task StalledBodyReturnsTimeout(string method)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new StalledStream()));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        client.Timeout = TimeSpan.FromMilliseconds(200);

        // Act
        var response = await SendAsync(client, method, TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Timeout, response.RestResult);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(response.Headers);
        Assert.IsType<TaskCanceledException>(response.InnerException);
        Assert.IsType<TimeoutException>(response.InnerException.InnerException);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task TimeoutIncludesTimeUntilHeaders(string method)
    {
        // Arrange
        using var handler = new StreamHandler(static async token =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(400), token).ConfigureAwait(false);
            return new StalledStream("{}"u8.ToArray(), TimeSpan.FromMilliseconds(400));
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        client.Timeout = TimeSpan.FromMilliseconds(600);

        // Act
        var response = await SendAsync(client, method, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Timeout, response.RestResult);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task StalledBodyCanceledReturnsCancel(string method)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new StalledStream()));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        // Act
        var response = await SendAsync(client, method, cts.Token)
            .WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken)
            .ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Cancel, response.RestResult);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public async Task InfiniteTimeoutReturnsSuccess(string method)
    {
        // Arrange
        using var handler = new StreamHandler(static _ => ValueTask.FromResult<Stream>(new StalledStream("{}"u8.ToArray(), TimeSpan.FromMilliseconds(10))));
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        client.Timeout = Timeout.InfiniteTimeSpan;

        // Act
        var response = await SendAsync(client, method, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
    }
}
