namespace Rester.Mocks;

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization.Metadata;

using Rester.Serializers;

internal sealed class FixedSerializer : ISerializer
{
    private readonly object value;

    public string ContentType => "application/x-fixed";

    public FixedSerializer(object value)
    {
        this.value = value;
    }

    [RequiresUnreferencedCode("JSON serialization may require types that cannot be statically analyzed.")]
    [RequiresDynamicCode("JSON serialization requires dynamic code.")]
    public ValueTask SerializeAsync<T>(Stream stream, T obj, CancellationToken cancel) => ValueTask.CompletedTask;

    public ValueTask SerializeAsync<T>(Stream stream, T obj, JsonTypeInfo<T> typeInfo, CancellationToken cancel) => ValueTask.CompletedTask;

    [RequiresUnreferencedCode("JSON deserialization may require types that cannot be statically analyzed.")]
    [RequiresDynamicCode("JSON deserialization requires dynamic code.")]
    public ValueTask<T?> DeserializeAsync<T>(Stream stream, CancellationToken cancel) => ValueTask.FromResult((T?)value);

    public ValueTask<T?> DeserializeAsync<T>(Stream stream, JsonTypeInfo<T> typeInfo, CancellationToken cancel) => ValueTask.FromResult((T?)value);
}
