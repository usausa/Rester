namespace Rester;

using System.Globalization;
using System.Net;
using System.Text;

public sealed class ValueFormatTests
{
    public static TheoryData<string> Cultures => ["ja-JP", "de-DE", "sv-SE"];

    private static readonly Dictionary<string, object> Values = new()
    {
        { "X-Double", 1.5 },
        { "X-Negative", -5 },
        { "X-DateTime", new DateTime(2026, 12, 29, 1, 2, 3, DateTimeKind.Utc) },
        { "X-DateTimeOffset", new DateTimeOffset(2026, 12, 29, 1, 2, 3, TimeSpan.FromHours(9)) },
        { "X-DateOnly", new DateOnly(2026, 12, 29) },
        { "X-TimeOnly", new TimeOnly(1, 2, 3) },
        { "X-String", "abc" }
    };

    private static readonly Dictionary<string, string> Expected = new()
    {
        { "X-Double", "1.5" },
        { "X-Negative", "-5" },
        { "X-DateTime", "2026-12-29T01:02:03.0000000Z" },
        { "X-DateTimeOffset", "2026-12-29T01:02:03.0000000+09:00" },
        { "X-DateOnly", "2026-12-29" },
        { "X-TimeOnly", "01:02:03.0000000" },
        { "X-String", "abc" }
    };

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task HeaderValuesInvariant(string culture)
    {
        // Arrange
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        var captured = new Dictionary<string, string>();
        using var handler = new TrackingHandler(request =>
        {
            foreach (var header in request.Headers)
            {
                captured[header.Key] = String.Join("|", header.Value);
            }

            return new TrackingResponse(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await client.SendAsync(HttpMethod.Get, "/test", Values, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(Expected, captured);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task HeaderMultipleValuesInvariant(string culture)
    {
        // Arrange
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        IEnumerable<string>? captured = null;
        using var handler = new TrackingHandler(request =>
        {
            captured = request.Headers.GetValues("X-Custom");
            return new TrackingResponse(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var headers = new Dictionary<string, object>
        {
            { "X-Custom", Values.Values.ToArray() }
        };

        // Act
        var response = await client.SendAsync(HttpMethod.Get, "/test", headers, TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        Assert.Equal(Expected.Values, captured);
    }

    public static TheoryData<object> ValueTypeSequences =>
    [
        (double[])[1.5, -2],
        (List<double>)[1.5, -2]
    ];

    [Theory]
    [MemberData(nameof(ValueTypeSequences))]
    public async Task HeaderValueTypeSequenceSentAsValues(object value)
    {
        // Arrange
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        IEnumerable<string>? captured = null;
        using var handler = new TrackingHandler(request =>
        {
            captured = request.Headers.GetValues("X-Custom");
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
        Assert.Equal(["1.5", "-2"], captured);
    }

    [Theory]
    [MemberData(nameof(Cultures))]
    public async Task MultipartParametersInvariant(string culture)
    {
        // Arrange
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        using var handler = new CaptureHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await client.MultipartUploadAsync("/test", new List<MultipartUploadEntry>(), Values, cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        var body = Encoding.UTF8.GetString(handler.Bodies[0]);
        Assert.All(Expected, x => Assert.Contains($"name={x.Key}\r\n\r\n{x.Value}\r\n", body, StringComparison.Ordinal));
    }
}
