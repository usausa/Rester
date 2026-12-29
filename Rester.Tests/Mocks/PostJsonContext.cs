namespace Rester.Mocks;

using System.Text.Json.Serialization;

[JsonSerializable(typeof(PostRequest))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class PostJsonContext : JsonSerializerContext;
