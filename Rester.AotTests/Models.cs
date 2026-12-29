namespace Rester.AotTests;

using System.Text.Json.Serialization;

internal sealed class Item
{
    public int Id { get; set; }

    public string Name { get; set; } = default!;
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Item))]
internal sealed partial class ItemJsonContext : JsonSerializerContext;
