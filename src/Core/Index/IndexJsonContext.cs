using System.Text.Json.Serialization;

namespace Index;

[JsonSourceGenerationOptions(WriteIndented = true, AllowTrailingCommas = true)]
[JsonSerializable(typeof(ObjectIndex))]
internal partial class IndexJsonContext : JsonSerializerContext { }
