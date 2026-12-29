namespace Rester;

using System.Collections;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;

using Rester.Internal;

public static partial class HttpClientExtensions
{
    private static RestResponse<T> MakeErrorResponse<T>(Exception e, HttpResponseMessage? response, CancellationToken cancel)
    {
        var statusCode = response?.StatusCode ?? 0;
        var headers = response?.Headers;
        var contentHeaders = response is null ? null : GetContentHeaders(response);
        return e switch
        {
            TaskCanceledException { InnerException: TimeoutException } tce => new RestResponse<T>(RestResult.Timeout, statusCode, headers, contentHeaders, tce, default),
            _ when cancel.IsCancellationRequested => new RestResponse<T>(RestResult.Cancel, statusCode, headers, contentHeaders, e, default),
            HttpRequestException hre => new RestResponse<T>(RestResult.RequestError, statusCode, headers, contentHeaders, hre, default),
            TaskCanceledException tce => new RestResponse<T>(RestResult.Cancel, statusCode, headers, contentHeaders, tce, default),
            OperationCanceledException oce => new RestResponse<T>(RestResult.Cancel, statusCode, headers, contentHeaders, oce, default),
            _ => new RestResponse<T>(RestResult.Unknown, statusCode, headers, contentHeaders, e, default)
        };
    }

    private static HttpContentHeaders GetContentHeaders(HttpResponseMessage response)
    {
        var headers = response.Content.Headers;
        headers.ContentLength ??= null;
        return headers;
    }

    private static bool HasContent(HttpResponseMessage response) =>
        (response.StatusCode is not (HttpStatusCode.NoContent or HttpStatusCode.ResetContent)) && (response.Content.Headers.ContentLength != 0);

    private static BodyTimeout? CreateBodyTimeout(HttpClient client, long started, CancellationToken cancel)
    {
        if (client.Timeout == Timeout.InfiniteTimeSpan)
        {
            return null;
        }

        var remaining = client.Timeout - TimeSpan.FromMilliseconds(Environment.TickCount64 - started);
        return BodyTimeout.Start(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, cancel);
    }

    private static RestResponse<T> MakeBodyTimeoutResponse<T>(HttpClient client, Exception e, HttpResponseMessage response)
    {
        var exception = new TaskCanceledException(
            $"The request was canceled due to the configured HttpClient.Timeout of {client.Timeout.TotalSeconds} seconds elapsing.",
            new TimeoutException(e.Message, e));
        return new RestResponse<T>(RestResult.Timeout, response.StatusCode, response.Headers, GetContentHeaders(response), exception, default);
    }

    private static bool IsReceiveError(Exception e) =>
        e is IOException or HttpRequestException;

    private static bool IsFileError(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static void ProcessHeaders(HttpRequestMessage request, IDictionary<string, object>? headers)
    {
        if (headers is null)
        {
            return;
        }

        foreach (var header in headers)
        {
            switch (header.Value)
            {
                case null:
                    throw new ArgumentException($"Header value is null. name=[{header.Key}]", nameof(headers));
                case string text:
                    AddHeader(request, header.Key, text);
                    break;
                case IEnumerable<string> ies:
                    AddHeader(request, header.Key, ToValues(ies));
                    break;
                case IEnumerable ie:
                    AddHeader(request, header.Key, ToValues(ie.Cast<object>().Select(ToText)));
                    break;
                default:
                    AddHeader(request, header.Key, ToText(header.Value));
                    break;
            }
        }
    }

    private static string ToText(object value) => value switch
    {
        DateTime or DateTimeOffset or DateOnly or TimeOnly => ((IFormattable)value).ToString("o", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    private static List<string> ToValues(IEnumerable<string?> values)
    {
        var list = new List<string>();
        foreach (var value in values)
        {
            list.Add(value ?? string.Empty);
        }

        return list;
    }

    private static void AddHeader(HttpRequestMessage request, string name, string value)
    {
        if (!request.Headers.TryAddWithoutValidation(name, value) &&
            ((request.Content is null) || !request.Content.Headers.TryAddWithoutValidation(name, value)))
        {
            throw new ArgumentException($"Invalid header. name=[{name}]");
        }
    }

    private static void AddHeader(HttpRequestMessage request, string name, List<string> values)
    {
        if (!request.Headers.TryAddWithoutValidation(name, values) &&
            ((request.Content is null) || !request.Content.Headers.TryAddWithoutValidation(name, values)))
        {
            throw new ArgumentException($"Invalid header. name=[{name}]");
        }
    }
}
