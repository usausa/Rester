namespace Rester;

using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;

using Rester.Internal;

public static partial class HttpClientExtensions
{
    public static ValueTask<IRestResponse> MultipartUploadAsync(
        this HttpClient client,
        string path,
        Stream stream,
        string name,
        string filename,
        IDictionary<string, object>? parameters = null,
        IDictionary<string, object>? headers = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.MultipartUploadAsync(RestConfig.Default, path, stream, name, filename, parameters, headers, compress, progress, cancel);
    }

    public static ValueTask<IRestResponse> MultipartUploadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        Stream stream,
        string name,
        string filename,
        IDictionary<string, object>? parameters = null,
        IDictionary<string, object>? headers = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.MultipartUploadAsync(config, path, [new MultipartUploadEntry(stream, name, filename, compress)], parameters, headers, progress, cancel);
    }

    public static ValueTask<IRestResponse> MultipartUploadAsync(
        this HttpClient client,
        string path,
        string name,
        string filename,
        IDictionary<string, object>? parameters = null,
        IDictionary<string, object>? headers = null,
        CompressOption compress = CompressOption.None,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.MultipartUploadAsync(RestConfig.Default, path, name, filename, parameters, headers, compress, progress, cancel);
    }

    public static async ValueTask<IRestResponse> MultipartUploadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        string name,
        string filename,
        IDictionary<string, object>? parameters = null,
        IDictionary<string, object>? headers = null,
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
            return await client.MultipartUploadAsync(config, path, [new MultipartUploadEntry(stream, name, fi.Name, compress)], parameters, headers, progress, cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsFileError(ex))
        {
            return new RestResponse<object>(RestResult.Unknown, 0, null, null, ex, default);
        }
    }

    public static ValueTask<IRestResponse> MultipartUploadAsync(
        this HttpClient client,
        string path,
        IList<MultipartUploadEntry> entries,
        IDictionary<string, object>? parameters = null,
        IDictionary<string, object>? headers = null,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        return client.MultipartUploadAsync(RestConfig.Default, path, entries, parameters, headers, progress, cancel);
    }

    public static async ValueTask<IRestResponse> MultipartUploadAsync(
        this HttpClient client,
        RestConfig config,
        string path,
        IList<MultipartUploadEntry> entries,
        IDictionary<string, object>? parameters = null,
        IDictionary<string, object>? headers = null,
        Action<long, long>? progress = null,
        CancellationToken cancel = default)
    {
        HttpResponseMessage? response = null;
#pragma warning disable CA1031
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path);
            using var multipart = new MultipartFormDataContent();

            if (parameters is not null)
            {
                foreach (var parameter in parameters)
                {
                    AddParameter(multipart, parameter.Key, parameter.Value);
                }
            }

            var total = progress is not null ? GetTotalLength(entries) : null;
            var offset = 0L;

            foreach (var upload in entries)
            {
                UploadProgress? uploadProgress = null;
                if ((progress is not null) && total.HasValue)
                {
                    uploadProgress = new UploadProgress(progress, offset, total.Value);
                    offset += upload.Stream.Length - upload.Stream.Position;
                }

#pragma warning disable CA2000
                var content = new UploadStreamContent(upload.Stream, config.TransferBufferSize, upload.Compress, uploadProgress, cancel);
                content.Headers.ContentType = new MediaTypeHeaderValue(upload.ContentType ?? config.DefaultUploadContentType);
                multipart.Add(content, upload.Name, upload.FileName);
#pragma warning restore CA2000
            }

            request.Content = multipart;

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

    private static void AddParameter(MultipartFormDataContent multipart, string name, object value)
    {
#pragma warning disable CA2000
        if ((value is byte[] bytes) && (value.GetType() == typeof(byte[])))
        {
            multipart.Add(new ByteArrayContent(bytes), name);
        }
        else if ((value is not JsonNode) && (ToSequence(value) is { } values))
        {
            foreach (var text in values)
            {
                multipart.Add(new StringContent(text), name);
            }
        }
        else
        {
            multipart.Add(new StringContent(ToText(value)), name);
        }
#pragma warning restore CA2000
    }

    private static long? GetTotalLength(IEnumerable<MultipartUploadEntry> entries)
    {
        var total = 0L;
        foreach (var upload in entries)
        {
            if (!upload.Stream.CanSeek)
            {
                return null;
            }

            total += upload.Stream.Length - upload.Stream.Position;
        }

        return total;
    }
}
