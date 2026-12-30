using System.IO.Compression;
using System.Text;

using Rester;
using Rester.AotTests;

static void Assert(bool condition, string message)
{
    if (!condition)
    {
        Console.Error.WriteLine($"FAIL: {message}");
        Environment.Exit(1);
    }
}

static string Decompress(byte[] data)
{
    using var stream = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
    using var reader = new StreamReader(stream);
    return reader.ReadToEnd();
}

static HttpClient CreateClient(EchoHandler handler) => new(handler) { BaseAddress = new Uri("http://localhost/") };

Console.WriteLine("Rester AOT smoke tests starting...");

const string json = """{"id":1,"name":"abc"}""";
var data = Enumerable.Range(0, 100_000).Select(static x => (byte)x).ToArray();

//--------------------------------------------------------------------------------
// Json
//--------------------------------------------------------------------------------
{
    using var handler = new EchoHandler(Encoding.UTF8.GetBytes(json));
    using var client = CreateClient(handler);
    var typeInfo = ItemJsonContext.Default.Item;
    var item = new Item { Id = 1, Name = "abc" };

    var get = await client.GetAsync("item", typeInfo).ConfigureAwait(false);
    Assert((get.RestResult == RestResult.Success) && (get.Content?.Name == "abc"), $"Get: {get.RestResult} {get.InnerException}");

    var post = await client.PostAsync("item", item, typeInfo, typeInfo).ConfigureAwait(false);
    Assert((post.RestResult == RestResult.Success) && (post.Content?.Id == 1), $"Post: {post.RestResult} {post.InnerException}");
    Assert(Encoding.UTF8.GetString(handler.Body) == json, $"Post body: {Encoding.UTF8.GetString(handler.Body)}");

    var gzip = await client.PostAsync("item", item, typeInfo, compress: CompressOption.Gzip).ConfigureAwait(false);
    Assert(gzip.RestResult == RestResult.Success, $"Post gzip: {gzip.RestResult} {gzip.InnerException}");
    Assert(Decompress(handler.Body) == json, "Post gzip body");
    Console.WriteLine("  [OK] Json");
}

//--------------------------------------------------------------------------------
// Config
//--------------------------------------------------------------------------------
{
    using var handler = new EchoHandler(Encoding.UTF8.GetBytes(json));
    using var client = CreateClient(handler);
    var config = new RestConfig().UseJsonSerializer(static options => options.WriteIndented = false);

    var response = await client.GetAsync(config, "item", ItemJsonContext.Default.Item, new Dictionary<string, object> { ["X-Value"] = 1.5 }).ConfigureAwait(false);
    Assert((response.RestResult == RestResult.Success) && (response.Content?.Name == "abc"), $"Config: {response.RestResult} {response.InnerException}");
    Assert(handler.Header == "1.5", $"Config header: {handler.Header}");
    Assert(response.ContentHeaders?.ContentLength == json.Length, "Config content headers");
    Console.WriteLine("  [OK] Config");
}

//--------------------------------------------------------------------------------
// Transfer
//--------------------------------------------------------------------------------
{
    using var handler = new EchoHandler(data);
    using var client = CreateClient(handler);
    var progress = 0L;

    using var output = new MemoryStream();
    var download = await client.DownloadAsync("file", output, progress: (current, _) => progress = current).ConfigureAwait(false);
    Assert((download.RestResult == RestResult.Success) && output.ToArray().AsSpan().SequenceEqual(data), $"Download: {download.RestResult} {download.InnerException}");
    Assert(progress == data.Length, $"Download progress: {progress}");

    using var input = new MemoryStream(data);
    var upload = await client.UploadAsync("file", input, progress: (current, _) => progress = current).ConfigureAwait(false);
    Assert((upload.RestResult == RestResult.Success) && handler.Body.AsSpan().SequenceEqual(data), $"Upload: {upload.RestResult} {upload.InnerException}");

    input.Position = 0;
    var multipart = await client.MultipartUploadAsync("file", input, "file", "file.bin", new Dictionary<string, object> { ["value"] = 1.5, ["values"] = new List<int> { 1, 2 } }).ConfigureAwait(false);
    Assert((multipart.RestResult == RestResult.Success) && (handler.Body.AsSpan().IndexOf(data) > 0), $"Multipart: {multipart.RestResult} {multipart.InnerException}");
    Assert(Encoding.Latin1.GetString(handler.Body).Split("name=values\r\n\r\n").Skip(1).Select(static x => x[..3]).SequenceEqual(["1\r\n", "2\r\n"]), "Multipart sequence");
    Console.WriteLine("  [OK] Transfer");
}

Console.WriteLine("All AOT smoke tests passed.");
