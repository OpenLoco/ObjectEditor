using System.Text.Json.Serialization;

namespace Common;

[JsonSerializable(typeof(VersionCheckBody))]
internal partial class CommonJsonContext : JsonSerializerContext { }
