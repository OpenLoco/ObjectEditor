using System.Buffers.Binary;
using System.IO;

namespace Dat.Types.Scores;

/// <summary>
/// The 0x10-byte header of Locomotion/OpenLoco's scores.dat: a packed ScenarioFolderState
/// (numFiles with a version byte in the top 8 bits, followed by totalFileSize) and the number
/// of ScenarioIndexEntry records that follow.
/// </summary>
public sealed record ScoresHeader
{
	public const int StructLength = 0x10;
	public const byte CurrentVersion = 1;
	public const uint FileCountMask = 0x00FFFFFF;

	/// <summary>The raw numFiles field, including the version byte in bits 24-31.</summary>
	public uint NumFilesAndVersion { get; init; }
	public ulong TotalFileSize { get; init; }
	public uint NumScenarios { get; init; }

	public byte Version => (byte)(NumFilesAndVersion >> 24);
	public uint NumFiles => NumFilesAndVersion & FileCountMask;

	public static ScoresHeader Create(uint numFiles, ulong totalFileSize, uint numScenarios = 0)
		=> new()
		{
			NumFilesAndVersion = (numFiles & FileCountMask) | ((uint)CurrentVersion << 24),
			TotalFileSize = totalFileSize,
			NumScenarios = numScenarios,
		};

	public static ScoresHeader Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < StructLength)
		{
			throw new InvalidDataException($"scores.dat header was {data.Length} bytes, expected {StructLength}");
		}

		return new ScoresHeader
		{
			NumFilesAndVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[0x00..]),
			TotalFileSize = BinaryPrimitives.ReadUInt64LittleEndian(data[0x04..]),
			NumScenarios = BinaryPrimitives.ReadUInt32LittleEndian(data[0x0C..]),
		};
	}

	public void Write(Span<byte> destination)
	{
		if (destination.Length < StructLength)
		{
			throw new ArgumentException($"Destination must be at least {StructLength} bytes", nameof(destination));
		}

		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x00..], NumFilesAndVersion);
		BinaryPrimitives.WriteUInt64LittleEndian(destination[0x04..], TotalFileSize);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x0C..], NumScenarios);
	}

	public byte[] ToBytes()
	{
		var bytes = new byte[StructLength];
		Write(bytes);
		return bytes;
	}
}
