using Gui.Services;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gui;

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
[JsonSerializable(typeof(StoredAccountSession))]
internal partial class GuiWebJsonContext : JsonSerializerContext { }
