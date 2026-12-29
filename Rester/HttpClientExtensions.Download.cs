namespace Rester;

using System.Buffers;
using System.Net.Http;

using Rester.Internal;

public static partial class HttpClientExtensions
{
    public static ValueTask<IRestResponse> DownloadAsync(
        this HttpClient client,
        string path,
        string filename,
        IDictionary<string, object>? headers = null,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.DownloadAsync(RestConfig.Default, path, filename, headers, progress, cancel);
    }

    public static async ValueTask<IRestResponse> DownloadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        string filename,
        IDictionary<string, object>? headers = null,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        IRestResponse? response = null;
        try
        {
            var temporary = Path.Join(Path.GetDirectoryName(Path.GetFullPath(filename)), Path.GetRandomFileName());
            var stream = new FileStream(temporary, FileMode.CreateNew);
            try
            {
                await using (stream.ConfigureAwait(false))
                {
                    response = await client.DownloadAsync(config, path, stream, headers, progress, cancel).ConfigureAwait(false);
                }

                if (response.IsSuccess())
                {
                    File.Move(temporary, filename, true);
                }

                return response;
            }
            finally
            {
                File.Delete(temporary);
            }
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return new RestResponse<object>(RestResult.Unknown, response?.StatusCode ?? 0, response?.Headers, response?.ContentHeaders, ex, default);
        }
    }

    public static ValueTask<IRestResponse> DownloadAsync(
        this HttpClient client,
        string path,
        Stream stream,
        IDictionary<string, object>? headers = null,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.DownloadAsync(RestConfig.Default, path, stream, headers, progress, cancel);
    }

    public static async ValueTask<IRestResponse> DownloadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        Stream stream,
        IDictionary<string, object>? headers = null,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        HttpResponseMessage? response = null;
#pragma warning disable CA1031
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);

            ProcessHeaders(request, headers);

            var started = Environment.TickCount64;
            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new RestResponse<object>(RestResult.HttpError, response.StatusCode, response.Headers, GetContentHeaders(response), null, default);
            }

            using var timeout = CreateBodyTimeout(client, started, cancel);
            var token = timeout?.Token ?? cancel;
#pragma warning disable CA2007
            await using var destination = new DestinationStream(stream);
#pragma warning restore CA2007
            try
            {
#pragma warning disable CA2007
                await using var input = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
#pragma warning restore CA2007

                if (progress is not null)
                {
                    var totalSize = response.Content.Headers.ContentLength ??
                                    config.LengthResolver?.Invoke(new LengthResolveContext(response));
                    if (totalSize.HasValue)
                    {
                        var buffer = ArrayPool<byte>.Shared.Rent(config.TransferBufferSize);
                        try
                        {
                            var totalProcessed = 0L;
                            int read;
                            while ((read = await input.ReadAsync(buffer.AsMemory(0, config.TransferBufferSize), token).ConfigureAwait(false)) > 0)
                            {
                                await destination.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);

                                totalProcessed += read;
                                progress(totalProcessed, totalSize.Value);
                            }
                        }
                        finally
                        {
                            ArrayPool<byte>.Shared.Return(buffer);
                        }

                        await destination.FlushAsync(token).ConfigureAwait(false);
                    }
                    else
                    {
                        await input.CopyToAsync(destination, config.TransferBufferSize, token).ConfigureAwait(false);
                        await destination.FlushAsync(token).ConfigureAwait(false);
                    }
                }
                else
                {
                    await input.CopyToAsync(destination, config.TransferBufferSize, token).ConfigureAwait(false);
                    await destination.FlushAsync(token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when ((timeout is not null) && timeout.Token.IsCancellationRequested && !cancel.IsCancellationRequested)
            {
                return MakeBodyTimeoutResponse<object>(client, ex, response);
            }
            catch (IOException ex) when (!destination.WriteFailed && !cancel.IsCancellationRequested)
            {
                return new RestResponse<object>(RestResult.RequestError, response.StatusCode, response.Headers, GetContentHeaders(response), ex, default);
            }

            return new RestResponse<object>(RestResult.Success, response.StatusCode, response.Headers, GetContentHeaders(response), null, default);
        }
        catch (Exception ex)
        {
            return MakeErrorResponse<object>(ex, response, cancel);
        }
        finally
        {
            response?.Dispose();
        }
#pragma warning restore CA1031
    }
}
