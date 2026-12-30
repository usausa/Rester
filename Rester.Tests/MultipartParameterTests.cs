namespace Rester;

using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http;

public sealed class MultipartParameterTests
{
    private enum ByteKind : byte
    {
        None,
        First,
        Second
    }

    private static async Task<IFormCollection> UploadAsync(params (string Name, object Value)[] parameters)
    {
        string? contentType = null;
        using var handler = new CaptureHandler(onSend: (request, _) => contentType = request.Content?.Headers.ContentType?.ToString());
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        var response = await client.MultipartUploadAsync(
            "/upload",
            new List<MultipartUploadEntry>(),
            parameters.ToDictionary(static x => x.Name, static x => x.Value),
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        Assert.Equal(RestResult.Success, response.RestResult);

#pragma warning disable CA2007
        await using var body = new MemoryStream(handler.Bodies[0]);
#pragma warning restore CA2007
        var context = new DefaultHttpContext
        {
            Request =
            {
                ContentType = contentType,
                Body = body
            }
        };
        return await context.Request.ReadFormAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
    }

    //--------------------------------------------------------------------------------
    // Sequence
    //--------------------------------------------------------------------------------

    public static TheoryData<object, string[]> Sequences => new()
    {
        { (string[])["v1", "v2"], ["v1", "v2"] },
        { (List<string>)["v1", "v2"], ["v1", "v2"] },
        { (string[])["v1"], ["v1"] },
        { (string?[])["v1", null, "v3"], ["v1", string.Empty, "v3"] },
        { (int[])[1, -2, 3], ["1", "-2", "3"] },
        { (List<double>)[1.5, -2], ["1.5", "-2"] },
        { (int?[])[1, null, 3], ["1", string.Empty, "3"] },
        { (object[])["v1", 1.5, "v3"], ["v1", "1.5", "v3"] },
        { (DateTime[])[new(2026, 12, 30, 1, 2, 3, DateTimeKind.Utc), new(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc)], ["2026-12-30T01:02:03.0000000Z", "2026-12-31T00:00:00.0000000Z"] },
        { (List<DateOnly>)[new(2026, 12, 30), new(2026, 12, 31)], ["2026-12-30", "2026-12-31"] },
        { Enumerable.Range(1, 3), ["1", "2", "3"] },
        { (ByteKind[])[ByteKind.First, ByteKind.Second], ["First", "Second"] },
        { (sbyte[])[1, -2], ["1", "-2"] }
    };

    [Theory]
    [MemberData(nameof(Sequences))]
    public async Task SequenceSentAsParts(object value, string[] expected)
    {
        // Arrange
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

        // Act
        var form = await UploadAsync(("Before", "b"), ("Values", value), ("After", "a")).ConfigureAwait(true);

        // Assert
        Assert.Equal(3, form.Count);
        Assert.Equal("b", form["Before"]);
        Assert.Equal(expected, form["Values"].ToArray());
        Assert.Equal("a", form["After"]);
    }

    public static TheoryData<object> EmptySequences =>
    [
        Array.Empty<string>(),
        new List<int>()
    ];

    [Theory]
    [MemberData(nameof(EmptySequences))]
    public async Task EmptySequenceNotSent(object value)
    {
        // Act
        var form = await UploadAsync(("Before", "b"), ("Values", value), ("After", "a")).ConfigureAwait(true);

        // Assert
        Assert.Equal(["Before", "After"], form.Keys);
    }

    //--------------------------------------------------------------------------------
    // Single
    //--------------------------------------------------------------------------------

    public static TheoryData<object, string> Singles => new()
    {
        { "abc", "abc" },
        { string.Empty, string.Empty },
        { "v1,v2", "v1,v2" },
        { 123, "123" },
        { true, "True" },
        { 'x', "x" },
        { DayOfWeek.Friday, "Friday" },
        { new Uri("http://localhost/a"), "http://localhost/a" }
    };

    [Theory]
    [MemberData(nameof(Singles))]
    public async Task SingleValueSentAsOnePart(object value, string expected)
    {
        // Act
        var form = await UploadAsync(("Value", value)).ConfigureAwait(true);

        // Assert
        Assert.Equal([expected], form["Value"].ToArray());
    }

    [Theory]
    [InlineData("{\"a\":1,\"b\":[1,2]}")]
    [InlineData("[1,\"x\"]")]
    [InlineData("[]")]
    public async Task JsonNodeSentAsOnePart(string json)
    {
        // Arrange
        var node = JsonNode.Parse(json)!;

        // Act
        var form = await UploadAsync(("Value", node)).ConfigureAwait(true);

        // Assert
        Assert.Equal([node.ToString()], form["Value"].ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2000)]
    public async Task ByteArraySentAsContent(int length)
    {
        // Arrange
        using var handler = new CaptureHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");
        var data = Enumerable.Range(0, length).Select(static x => (byte)x).ToArray();

        // Act
        var response = await client.MultipartUploadAsync(
            "/upload",
            new List<MultipartUploadEntry>(),
            new Dictionary<string, object> { { "Value", data } },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Success, response.RestResult);
        var body = handler.Bodies[0];
        var start = body.AsSpan().IndexOf("name=Value\r\n\r\n"u8) + 14;
        Assert.Equal(data, body[start..(start + length)]);
        Assert.StartsWith("\r\n--", Encoding.Latin1.GetString(body, start + length, body.Length - start - length), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NullValueUnknown()
    {
        // Arrange
        using var handler = new CaptureHandler();
        using var client = new HttpClient(handler, disposeHandler: false);
        client.BaseAddress = new Uri("http://localhost/");

        // Act
        var response = await client.MultipartUploadAsync(
            "/upload",
            new List<MultipartUploadEntry>(),
            new Dictionary<string, object> { { "Value", null! } },
            cancel: TestContext.Current.CancellationToken).ConfigureAwait(true);

        // Assert
        Assert.Equal(RestResult.Unknown, response.RestResult);
        Assert.IsType<NullReferenceException>(response.InnerException);
        Assert.Empty(handler.Bodies);
    }
}
