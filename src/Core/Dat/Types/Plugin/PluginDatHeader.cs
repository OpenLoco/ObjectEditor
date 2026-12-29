using System.Buffers.Binary;
using System.IO;

namespace Dat.Types.Plugin;

/// <summary>
/// The 0x14-byte header of Locomotion's vanilla plugin.dat object index (OpenLoco's IndexHeader):
/// an ObjectFolderState (object count with a version byte in the top 8 bits, total object file size,
/// XOR/rotate hash of last-write times), the byte length of the packed entry data, and a second
/// object count that also includes corrupt .dat files.
/// </summary>
public sealed record PluginDatHeader
{
	public const int StructLength = 0x14;
	public const byte CurrentVersion = 1;
	public const uint ObjectCountMask = 0x00FFFFFF;
	public const uint VersionMarker = (uint)CurrentVersion << 24;

	/// <summary>The raw ObjectFolderState.numObjects field, including the version byte in bits 24-31.</summary>
	public uint NumObjectsAndVersion { get; init; }
	public uint TotalFileSize { get; init; }
	public uint DateHash { get; init; }
	/// <summary>Byte length of the packed entry area that follows this header.</summary>
	public uint FileSize { get; init; }
	/// <summary>Duplicates <see cref="ObjectCount"/> but includes corrupt .dat files.</summary>
	public uint NumObjects { get; init; }

	public byte Version => (byte)(NumObjectsAndVersion >> 24);
	public uint ObjectCount => NumObjectsAndVersion & ObjectCountMask;

	public static PluginDatHeader Create(uint numObjects, uint totalFileSize, uint dateHash, uint fileSize = 0, uint? storedNumObjects = null)
		=> new()
		{
			NumObjectsAndVersion = VersionMarker | (numObjects & ObjectCountMask),
			TotalFileSize = totalFileSize,
			DateHash = dateHash,
			FileSize = fileSize,
			NumObjects = storedNumObjects ?? numObjects,
		};

	public static PluginDatHeader Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < StructLength)
		{
			throw new InvalidDataException($"plugin.dat header was {data.Length} bytes, expected {StructLength}");
		}

		return new PluginDatHeader
		{
			NumObjectsAndVersion = BinaryPrimitives.ReadUInt32LittleEndian(data[0x00..]),
			TotalFileSize = BinaryPrimitives.ReadUInt32LittleEndian(data[0x04..]),
			DateHash = BinaryPrimitives.ReadUInt32LittleEndian(data[0x08..]),
			FileSize = BinaryPrimitives.ReadUInt32LittleEndian(data[0x0C..]),
			NumObjects = BinaryPrimitives.ReadUInt32LittleEndian(data[0x10..]),
		};
	}

	public void Write(Span<byte> destination)
	{
		if (destination.Length < StructLength)
		{
			throw new ArgumentException($"Destination must be at least {StructLength} bytes", nameof(destination));
		}

		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x00..], NumObjectsAndVersion);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x04..], TotalFileSize);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x08..], DateHash);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x0C..], FileSize);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x10..], NumObjects);
	}

	public byte[] ToBytes()
	{
		var bytes = new byte[StructLength];
		Write(bytes);
		return bytes;
	}
}