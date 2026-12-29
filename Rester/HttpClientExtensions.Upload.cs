namespace Rester;

using System.Net.Http;
using System.Net.Http.Headers;

using Rester.Internal;

public static partial class HttpClientExtensions
{
    public static ValueTask<IRestResponse> UploadAsync(
        this HttpClient client,
        string path,
        string filename,
        IDictionary<string, object>? headers = null,
        string? contentType = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.UploadAsync(RestConfig.Default, path, filename, headers, contentType, compress, progress, cancel);
    }

    public static async ValueTask<IRestResponse> UploadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        string filename,
        IDictionary<string, object>? headers = null,
        string? contentType = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        try
        {
            var fi = new FileInfo(filename);
#pragma warning disable CA2007
            await using var stream = fi.OpenRead();
#pragma warning restore CA2007
            return await client.UploadAsync(config, path, stream, headers, contentType, compress, progress, cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return new RestResponse<object>(RestResult.Unknown, 0, null, null, ex, default);
        }
    }

    public static ValueTask<IRestResponse> UploadAsync(
        this HttpClient client,
        string path,
        Stream stream,
        IDictionary<string, object>? headers = null,
        string? contentType = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.UploadAsync(RestConfig.Default, path, stream, headers, contentType, compress, progress, cancel);
    }

    public static async ValueTask<IRestResponse> UploadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        Stream stream,
        IDictionary<string, object>? headers = null,
        string? contentType = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        HttpResponseMessage? response = null;
#pragma warning disable CA1031
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);

            var uploadProgress = (progress is not null) && stream.CanSeek ? new UploadProgress(progress, 0, stream.Length - stream.Position) : null;

            var content = new UploadStreamContent(stream, config.TransferBufferSize, compress, uploadProgress, cancel);
            content.Headers.ContentType = new MediaTypeHeaderValue(contentType ?? config.DefaultUploadContentType);
            request.Content = content;

            ProcessHeaders(request, headers);

            response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new RestResponse<object>(RestResult.HttpError, response.StatusCode, response.Headers, GetContentHeaders(response), null, default);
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
