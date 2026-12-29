using Dat.Types.Plugin;
using Dat.Types.Scores;
using Definitions.ObjectModels.Types;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Gui.ViewModels;

public sealed class PluginDatEntryViewModel
{
	readonly string searchHaystack;

	public PluginDatEntryViewModel(PluginDatEntry model, int index)
	{
		Model = model;
		Index = index;

		DisplayName = !string.IsNullOrWhiteSpace(model.DisplayName)
			? model.DisplayName
			: !string.IsNullOrWhiteSpace(model.Filename)
				? model.Filename
				: $"Object {index + 1}";

		searchHaystack = string.Join('\n',
		[
			DisplayName,
			model.Filename,
			model.Header.Name,
			ObjectTypeText,
			SourceGameText,
			FlagsText,
			ChecksumText,
			RequiredObjectsText,
			AlsoLoadObjectsText,
		]);
	}

	public PluginDatEntry Model { get; }
	public int Index { get; }

	public string DisplayName { get; }
	public string Filename => Model.Filename;
	public string ObjectName => string.IsNullOrWhiteSpace(Model.Header.Name) ? "(unnamed)" : Model.Header.Name;
	public string ObjectTypeText => FormatObjectType(Model.RawObjectType);
	public string SourceGameText => FormatSourceGame(Model.SourceGame);
	public string FlagsText => $"0x{Model.Header.Flags:X8}";
	public string ChecksumText => $"0x{Model.Header.Checksum:X8}";
	public string DecodedFileSizeText => $"{Model.DecodedFileSize.ToString("N0", CultureInfo.InvariantCulture)} bytes";
	public string SerializedLengthText => $"{Model.SerializedLength.ToString("N0", CultureInfo.InvariantCulture)} bytes";
	public string NumImagesText => Model.NumImages.ToString("N0", CultureInfo.InvariantCulture);
	public string IntelligenceText => Model.Intelligence.ToString(CultureInfo.InvariantCulture);
	public string AggressivenessText => Model.Aggressiveness.ToString(CultureInfo.InvariantCulture);
	public string CompetitivenessText => Model.Competitiveness.ToString(CultureInfo.InvariantCulture);
	public string Header3PaddingHex => FormatBytes(Model.Header3Padding);
	public string RequiredObjectsText => FormatObjectList(Model.RequiredObjects);
	public string AlsoLoadObjectsText => FormatObjectList(Model.AlsoLoadObjects);
	public string RequiredObjectsCountText => $"{Model.RequiredObjects.Count} {Plural(Model.RequiredObjects.Count, "object", "objects")}";
	public string AlsoLoadObjectsCountText => $"{Model.AlsoLoadObjects.Count} {Plural(Model.AlsoLoadObjects.Count, "object", "objects")}";

	public bool Matches(string term)
		=> searchHaystack.Contains(term, StringComparison.OrdinalIgnoreCase);

	public static string FormatObjectType(byte type)
		=> Enum.IsDefined(typeof(ObjectType), type)
			? $"{(ObjectType)type} ({type})"
			: $"Unknown ({type})";

	public static string FormatSourceGame(byte sourceGame)
		=> sourceGame switch
		{
			0 => "Custom (0)",
			1 => "Data (1)",
			2 => "Vanilla (2)",
			3 => "OpenLoco (3)",
			_ => $"Unknown ({sourceGame})",
		};

	static string FormatObjectList(List<OpenLocoObjectHeader> objects)
		=> objects.Count == 0
			? "None"
			: string.Join(", ", objects.Select(x => string.IsNullOrWhiteSpace(x.Name) ? $"(unnamed 0x{x.Checksum:X8})" : $"{x.Name} (0x{x.Checksum:X8})"));

	static string FormatBytes(byte[] bytes)
		=> bytes.Length == 0 ? "(none)" : string.Join(' ', bytes.Select(x => x.ToString("X2")));

	static string Plural(int value, string singular, string plural)
		=> value == 1 ? singular : plural;
}

public sealed record PluginTypeOption(byte? Type, string Label)
{
	public override string ToString() => Label;
}