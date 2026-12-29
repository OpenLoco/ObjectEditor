using Definitions.ObjectModels.Types;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Gui;

[JsonSourceGenerationOptions(WriteIndented = true, AllowTrailingCommas = true)]
[JsonSerializable(typeof(EditorSettings))]
[JsonSerializable(typeof(ColourTheme))]
[JsonSerializable(typeof(List<ObjectModelHeader>))]
internal partial class GuiJsonContext : JsonSerializerContext { }
