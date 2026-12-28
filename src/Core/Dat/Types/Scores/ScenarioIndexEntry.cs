using System.Buffers.Binary;
using System.IO;

namespace Dat.Types.Scores;

/// <summary>
/// A packed 0x4478-byte OpenLoco ScenarioIndexEntry. All fixed char arrays and padding are kept as
/// raw bytes so unchanged entries round-trip byte-for-byte.
/// </summary>
public sealed class ScenarioIndexEntry
{
	public const int StructLength = 0x4478;
	public const int FilenameLength = 0x100;
	public const int ScenarioNameLength = 0x40;
	public const int DescriptionLength = 0x100;
	public const int HighscoreNameLength = 0x100;
	public const int ObjectiveLength = 0x100;
	public const int PaddingLength = 0x1D;
	public const int PreviewWidth = 128;
	public const int PreviewHeight = 128;
	public const int PreviewLength = PreviewWidth * PreviewHeight;

	public const int FilenameOffset = 0x000;
	public const int CategoryOffset = 0x100;
	public const int NumCompetingCompaniesOffset = 0x101;
	public const int CompetingCompanyDelayOffset = 0x102;
	public const int PaddingOffset = 0x103;
	public const int StartYearOffset = 0x120;
	public const int CompletedMonthsOffset = 0x122;
	public const int ScenarioNameOffset = 0x124;
	public const int DescriptionOffset = 0x164;
	public const int FlagsOffset = 0x264;
	public const int HighscoreNameOffset = 0x268;
	public const int ObjectiveOffset = 0x368;
	public const int CurrencyOffset = 0x468;
	public const int PreviewOffset = 0x478;

	byte[] filename = new byte[FilenameLength];
	byte[] scenarioName = new byte[ScenarioNameLength];
	byte[] description = new byte[DescriptionLength];
	byte[] highscoreName = new byte[HighscoreNameLength];
	byte[] objective = new byte[ObjectiveLength];
	byte[] padding = new byte[PaddingLength];
	byte[] preview = new byte[PreviewLength];

	public byte[] FilenameBytes
	{
		get => filename;
		set => filename = CopyFixed(value, FilenameLength);
	}

	public byte[] ScenarioNameBytes
	{
		get => scenarioName;
		set => scenarioName = CopyFixed(value, ScenarioNameLength);
	}

	public byte[] DescriptionBytes
	{
		get => description;
		set => description = CopyFixed(value, DescriptionLength);
	}

	public byte[] HighscoreNameBytes
	{
		get => highscoreName;
		set => highscoreName = CopyFixed(value, HighscoreNameLength);
	}

	public byte[] ObjectiveBytes
	{
		get => objective;
		set => objective = CopyFixed(value, ObjectiveLength);
	}

	public byte[] Padding
	{
		get => padding;
		set => padding = CopyFixed(value, PaddingLength);
	}

	public byte[] Preview
	{
		get => preview;
		set => preview = CopyFixed(value, PreviewLength);
	}

	public string Filename
	{
		get => ScoresStringCodec.Decode(filename);
		set => ScoresStringCodec.Encode(value, filename);
	}

	public string ScenarioName
	{
		get => ScoresStringCodec.Decode(scenarioName);
		set => ScoresStringCodec.Encode(value, scenarioName);
	}

	public string Description
	{
		get => ScoresStringCodec.Decode(description);
		set => ScoresStringCodec.Encode(value, description);
	}

	public string HighscoreName
	{
		get => ScoresStringCodec.Decode(highscoreName);
		set => ScoresStringCodec.Encode(value, highscoreName);
	}

	public string Objective
	{
		get => ScoresStringCodec.Decode(objective);
		set => ScoresStringCodec.Encode(value, objective);
	}

	public byte Category { get; set; }
	public byte NumCompetingCompanies { get; set; }
	public byte CompetingCompanyDelay { get; set; }
	public ushort StartYear { get; set; }
	public ushort CompletedMonths { get; set; }
	public ScenarioIndexFlags Flags { get; set; }
	public OpenLocoObjectHeader Currency { get; set; } = new();

	public bool IsFlag0Set => Flags.HasFlag(ScenarioIndexFlags.Flag0);
	public bool IsCompleted => Flags.HasFlag(ScenarioIndexFlags.Completed);
	public bool HasPreviewImage => Flags.HasFlag(ScenarioIndexFlags.HasPreviewImage);

	public static ScenarioIndexEntry Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < StructLength)
		{
			throw new InvalidDataException($"Scenario index entry was {data.Length} bytes, expected {StructLength}");
		}

		return new ScenarioIndexEntry
		{
			FilenameBytes = data.Slice(FilenameOffset, FilenameLength).ToArray(),
			Category = data[CategoryOffset],
			NumCompetingCompanies = data[NumCompetingCompaniesOffset],
			CompetingCompanyDelay = data[CompetingCompanyDelayOffset],
			Padding = data.Slice(PaddingOffset, PaddingLength).ToArray(),
			StartYear = BinaryPrimitives.ReadUInt16LittleEndian(data[StartYearOffset..]),
			CompletedMonths = BinaryPrimitives.ReadUInt16LittleEndian(data[CompletedMonthsOffset..]),
			ScenarioNameBytes = data.Slice(ScenarioNameOffset, ScenarioNameLength).ToArray(),
			DescriptionBytes = data.Slice(DescriptionOffset, DescriptionLength).ToArray(),
			Flags = (ScenarioIndexFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[FlagsOffset..]),
			HighscoreNameBytes = data.Slice(HighscoreNameOffset, HighscoreNameLength).ToArray(),
			ObjectiveBytes = data.Slice(ObjectiveOffset, ObjectiveLength).ToArray(),
			Currency = OpenLocoObjectHeader.Read(data.Slice(CurrencyOffset, OpenLocoObjectHeader.StructLength)),
			Preview = data.Slice(PreviewOffset, PreviewLength).ToArray(),
		};
	}

	public void Write(Span<byte> destination)
	{
		if (destination.Length < StructLength)
		{
			throw new ArgumentException($"Destination must be at least {StructLength} bytes", nameof(destination));
		}

		filename.AsSpan(0, FilenameLength).CopyTo(destination[FilenameOffset..]);
		destination[CategoryOffset] = Category;
		destination[NumCompetingCompaniesOffset] = NumCompetingCompanies;
		destination[CompetingCompanyDelayOffset] = CompetingCompanyDelay;
		padding.AsSpan(0, PaddingLength).CopyTo(destination[PaddingOffset..]);
		BinaryPrimitives.WriteUInt16LittleEndian(destination[StartYearOffset..], StartYear);
		BinaryPrimitives.WriteUInt16LittleEndian(destination[CompletedMonthsOffset..], CompletedMonths);
		scenarioName.AsSpan(0, ScenarioNameLength).CopyTo(destination[ScenarioNameOffset..]);
		description.AsSpan(0, DescriptionLength).CopyTo(destination[DescriptionOffset..]);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[FlagsOffset..], (uint)Flags);
		highscoreName.AsSpan(0, HighscoreNameLength).CopyTo(destination[HighscoreNameOffset..]);
		objective.AsSpan(0, ObjectiveLength).CopyTo(destination[ObjectiveOffset..]);
		Currency.Write(destination.Slice(CurrencyOffset, OpenLocoObjectHeader.StructLength));
		preview.AsSpan(0, PreviewLength).CopyTo(destination[PreviewOffset..]);
	}

	public byte[] ToBytes()
	{
		var bytes = new byte[StructLength];
		Write(bytes);
		return bytes;
	}

	static byte[] CopyFixed(byte[]? source, int length)
	{
		var result = new byte[length];
		if (source != null)
		{
			source.AsSpan(0, Math.Min(source.Length, length)).CopyTo(result);
		}

		return result;
	}
}
