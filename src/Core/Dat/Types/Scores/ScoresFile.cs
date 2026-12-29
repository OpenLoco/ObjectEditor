using System.IO;

namespace Dat.Types.Scores;

/// <summary>
/// A parsed Locomotion/OpenLoco scores.dat file: a 0x10-byte ScoresHeader followed by
/// NumScenarios packed ScenarioIndexEntry records. Any bytes beyond the declared entries are
/// preserved so saved files round-trip exactly.
/// </summary>
public sealed class ScoresFile
{
	public ScoresHeader Header { get; set; } = ScoresHeader.Create(0, 0);
	public List<ScenarioIndexEntry> Scenarios { get; set; } = [];
	public byte[] TrailingData { get; set; } = [];

	public static ScoresFile Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < ScoresHeader.StructLength)
		{
			throw new InvalidDataException($"scores.dat is {data.Length} bytes, expected at least {ScoresHeader.StructLength} for its header");
		}

		var header = ScoresHeader.Read(data);
		if (header.Version != ScoresHeader.CurrentVersion)
		{
			throw new InvalidDataException($"Unsupported scores.dat version {header.Version}; expected {ScoresHeader.CurrentVersion}");
		}

		if (header.NumScenarios > header.NumFiles)
		{
			throw new InvalidDataException($"scores.dat header is inconsistent: {header.NumScenarios} scenarios exceeds its {header.NumFiles} file count");
		}

		var entriesLength = (ulong)header.NumScenarios * ScenarioIndexEntry.StructLength;
		var expectedLength = (ulong)ScoresHeader.StructLength + entriesLength;
		if (expectedLength > (ulong)data.Length)
		{
			throw new InvalidDataException($"scores.dat is truncated: header declares {header.NumScenarios} scenario(s) ({expectedLength} bytes), file is {data.Length} bytes");
		}

		var scenarios = new List<ScenarioIndexEntry>((int)header.NumScenarios);
		var offset = ScoresHeader.StructLength;
		for (var i = 0; i < header.NumScenarios; i++)
		{
			scenarios.Add(ScenarioIndexEntry.Read(data.Slice(offset, ScenarioIndexEntry.StructLength)));
			offset += ScenarioIndexEntry.StructLength;
		}

		return new ScoresFile
		{
			Header = header,
			Scenarios = scenarios,
			TrailingData = data[offset..].ToArray(),
		};
	}

	public static ScoresFile ReadFile(string path)
		=> Read(File.ReadAllBytes(path));

	public byte[] Write()
	{
		var header = Header with { NumScenarios = (uint)Scenarios.Count };
		var totalLength = ScoresHeader.StructLength + (Scenarios.Count * ScenarioIndexEntry.StructLength) + TrailingData.Length;
		var bytes = new byte[totalLength];
		header.Write(bytes);

		var offset = ScoresHeader.StructLength;
		foreach (var scenario in Scenarios)
		{
			scenario.Write(bytes.AsSpan(offset, ScenarioIndexEntry.StructLength));
			offset += ScenarioIndexEntry.StructLength;
		}

		TrailingData.CopyTo(bytes, offset);
		return bytes;
	}

	public void WriteFile(string path)
		=> File.WriteAllBytes(path, Write());
}
