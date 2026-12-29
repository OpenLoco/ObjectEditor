using System.Buffers.Binary;
using System.IO;
using System.Text;
using Dat.Types.Scores;

namespace Dat.Types.Plugin;

/// <summary>
/// A single packed entry in Locomotion's vanilla plugin.dat object index (OpenLoco's
/// ObjectIndexEntry): the object header and ID, the .dat filename, the decoded object size, the
/// display name, ObjectHeader3 metadata and the lists of required and also-load objects. The
/// NUL-terminated strings are kept as raw bytes so unmodified entries round-trip byte-for-byte.
/// </summary>
public sealed class PluginDatEntry
{
	public const int Header3Length = 12;
	public const int Header3PaddingLength = 5;
	public const int MinimumLength = OpenLocoObjectHeader.StructLength + 1 + sizeof(uint) + 1 + Header3Length + 1 + 1;
	public const uint ObjectTypeMask = 0x3F;
	public const uint SourceGameMask = 0x03;

	public OpenLocoObjectHeader Header { get; set; } = new();

	byte[] filenameBytes = [(byte)0];
	byte[] displayNameBytes = [(byte)0];

	/// <summary>The raw object filename bytes, including the trailing NUL terminator.</summary>
	public byte[] FilenameBytes
	{
		get => filenameBytes;
		set => filenameBytes = EnsureNulTerminated(value);
	}

	public string Filename
	{
		get => ScoresStringCodec.Decode(filenameBytes);
		set => filenameBytes = EncodeNulTerminated(value);
	}

	/// <summary>The in-memory decoded size of the referenced .DAT object.</summary>
	public uint DecodedFileSize { get; set; }

	/// <summary>The raw display name bytes, including the trailing NUL terminator.</summary>
	public byte[] DisplayNameBytes
	{
		get => displayNameBytes;
		set => displayNameBytes = EnsureNulTerminated(value);
	}

	public string DisplayName
	{
		get => ScoresStringCodec.Decode(displayNameBytes);
		set => displayNameBytes = EncodeNulTerminated(value);
	}

	/// <summary>Number of images (ObjectHeader3.var_00).</summary>
	public uint NumImages { get; set; }
	public byte Intelligence { get; set; }
	public byte Aggressiveness { get; set; }
	public byte Competitiveness { get; set; }
	public byte[] Header3Padding { get; set; } = new byte[Header3PaddingLength];

	/// <summary>Objects that must also be installed for this object to be usable.</summary>
	public List<OpenLocoObjectHeader> RequiredObjects { get; set; } = [];

	/// <summary>Objects that are also loaded when this entry's object is selected (used when picking categories).</summary>
	public List<OpenLocoObjectHeader> AlsoLoadObjects { get; set; } = [];

	/// <summary>The low 6 bits of the object header flags, matching <see cref="Definitions.ObjectModels.Types.ObjectType"/>.</summary>
	public byte RawObjectType => (byte)(Header.Flags & ObjectTypeMask);

	/// <summary>The source game bits of the object header flags: 0 custom, 1 data, 2 vanilla, 3 OpenLoco.</summary>
	public byte SourceGame => (byte)((Header.Flags >> 6) & SourceGameMask);

	public int SerializedLength =>
		OpenLocoObjectHeader.StructLength
		+ filenameBytes.Length
		+ sizeof(uint)
		+ displayNameBytes.Length
		+ Header3Length
		+ 1 + (RequiredObjects.Count * OpenLocoObjectHeader.StructLength)
		+ 1 + (AlsoLoadObjects.Count * OpenLocoObjectHeader.StructLength);

	public static PluginDatEntry Read(ReadOnlySpan<byte> data, ref int offset)
	{
		var header = OpenLocoObjectHeader.Read(ReadSlice(data, ref offset, OpenLocoObjectHeader.StructLength, "object header"));
		var filename = ReadNulTerminated(data, ref offset, "object filename");
		var decodedFileSize = ReadUInt32(data, ref offset, "decoded object size");
		var displayName = ReadNulTerminated(data, ref offset, "object display name");
		var numImages = ReadUInt32(data, ref offset, "object image count");
		var intelligence = ReadByte(data, ref offset, "object intelligence");
		var aggressiveness = ReadByte(data, ref offset, "object aggressiveness");
		var competitiveness = ReadByte(data, ref offset, "object competitiveness");
		var padding = ReadSlice(data, ref offset, Header3PaddingLength, "object header padding").ToArray();
		var requiredCount = ReadByte(data, ref offset, "required object count");
		var required = ReadObjectHeaders(data, ref offset, requiredCount, "required");
		var alsoLoadCount = ReadByte(data, ref offset, "also-load object count");
		var alsoLoad = ReadObjectHeaders(data, ref offset, alsoLoadCount, "also-load");

		return new PluginDatEntry
		{
			Header = header,
			FilenameBytes = filename,
			DecodedFileSize = decodedFileSize,
			DisplayNameBytes = displayName,
			NumImages = numImages,
			Intelligence = intelligence,
			Aggressiveness = aggressiveness,
			Competitiveness = competitiveness,
			Header3Padding = padding,
			RequiredObjects = required,
			AlsoLoadObjects = alsoLoad,
		};
	}

	public void Write(Span<byte> destination)
	{
		var length = SerializedLength;
		if (destination.Length < length)
		{
			throw new ArgumentException($"Destination must be at least {length} bytes", nameof(destination));
		}

		if (RequiredObjects.Count > byte.MaxValue)
		{
			throw new InvalidOperationException($"An index entry cannot reference more than {byte.MaxValue} required objects");
		}

		if (AlsoLoadObjects.Count > byte.MaxValue)
		{
			throw new InvalidOperationException($"An index entry cannot reference more than {byte.MaxValue} also-load objects");
		}

		var offset = 0;
		Header.Write(destination.Slice(offset, OpenLocoObjectHeader.StructLength));
		offset += OpenLocoObjectHeader.StructLength;
		filenameBytes.CopyTo(destination[offset..]);
		offset += filenameBytes.Length;
		BinaryPrimitives.WriteUInt32LittleEndian(destination[offset..], DecodedFileSize);
		offset += sizeof(uint);
		displayNameBytes.CopyTo(destination[offset..]);
		offset += displayNameBytes.Length;
		BinaryPrimitives.WriteUInt32LittleEndian(destination[offset..], NumImages);
		offset += sizeof(uint);
		destination[offset++] = Intelligence;
		destination[offset++] = Aggressiveness;
		destination[offset++] = Competitiveness;
		destination.Slice(offset, Header3PaddingLength).Clear();
		Header3Padding.AsSpan(0, Math.Min(Header3Padding.Length, Header3PaddingLength)).CopyTo(destination[offset..]);
		offset += Header3PaddingLength;
		destination[offset++] = (byte)RequiredObjects.Count;
		foreach (var required in RequiredObjects)
		{
			required.Write(destination.Slice(offset, OpenLocoObjectHeader.StructLength));
			offset += OpenLocoObjectHeader.StructLength;
		}

		destination[offset++] = (byte)AlsoLoadObjects.Count;
		foreach (var alsoLoad in AlsoLoadObjects)
		{
			alsoLoad.Write(destination.Slice(offset, OpenLocoObjectHeader.StructLength));
			offset += OpenLocoObjectHeader.StructLength;
		}
	}

	public byte[] ToBytes()
	{
		var bytes = new byte[SerializedLength];
		Write(bytes);
		return bytes;
	}

	static ReadOnlySpan<byte> ReadSlice(ReadOnlySpan<byte> data, ref int offset, int length, string what)
	{
		if (offset > data.Length - length)
		{
			throw new InvalidDataException($"plugin.dat is truncated while reading {what} at offset 0x{offset:X} (needed {length} byte(s), {Math.Max(0, data.Length - offset)} available)");
		}

		var slice = data.Slice(offset, length);
		offset += length;
		return slice;
	}

	static byte ReadByte(ReadOnlySpan<byte> data, ref int offset, string what)
		=> ReadSlice(data, ref offset, 1, what)[0];

	static uint ReadUInt32(ReadOnlySpan<byte> data, ref int offset, string what)
		=> BinaryPrimitives.ReadUInt32LittleEndian(ReadSlice(data, ref offset, sizeof(uint), what));

	static byte[] ReadNulTerminated(ReadOnlySpan<byte> data, ref int offset, string what)
	{
		if (offset >= data.Length)
		{
			throw new InvalidDataException($"plugin.dat is truncated while reading {what} at offset 0x{offset:X}: no data left");
		}

		var terminator = data[offset..].IndexOf((byte)0);
		if (terminator < 0)
		{
			throw new InvalidDataException($"plugin.dat is truncated while reading {what}: no NUL terminator before offset 0x{data.Length:X}");
		}

		var result = data.Slice(offset, terminator + 1).ToArray();
		offset += terminator + 1;
		return result;
	}

	static List<OpenLocoObjectHeader> ReadObjectHeaders(ReadOnlySpan<byte> data, ref int offset, byte count, string what)
	{
		var result = new List<OpenLocoObjectHeader>(count);
		for (var i = 0; i < count; i++)
		{
			var slice = ReadSlice(data, ref offset, OpenLocoObjectHeader.StructLength, $"{what} object header #{i}");
			result.Add(OpenLocoObjectHeader.Read(slice));
		}

		return result;
	}

	static byte[] EnsureNulTerminated(byte[]? value)
	{
		if (value == null)
		{
			return [(byte)0];
		}

		if (Array.IndexOf(value, (byte)0) >= 0)
		{
			return value;
		}

		var result = new byte[value.Length + 1];
		value.CopyTo(result, 0);
		return result;
	}

	static byte[] EncodeNulTerminated(string? value)
	{
		var encoded = Encoding.UTF8.GetBytes(value ?? string.Empty);
		var result = new byte[encoded.Length + 1];
		encoded.CopyTo(result, 0);
		return result;
	}
}

/// <summary>
/// A parsed Locomotion vanilla plugin.dat object index: a 0x14-byte PluginDatHeader followed by
/// the packed PluginDatEntry records occupying Header.FileSize bytes. Any bytes beyond the
/// declared entry area are preserved so saved files round-trip exactly.
/// </summary>
public sealed class PluginDatFile
{
	const uint ModernIndexVersion = 5;

	public PluginDatHeader Header { get; set; } = PluginDatHeader.Create(0, 0, 0);
	public List<PluginDatEntry> Entries { get; set; } = [];
	public byte[] TrailingData { get; set; } = [];

	public static PluginDatFile Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < PluginDatHeader.StructLength)
		{
			throw new InvalidDataException($"plugin.dat is {data.Length} bytes, expected at least {PluginDatHeader.StructLength} for its header");
		}

		var header = PluginDatHeader.Read(data);
		if (header.Version != PluginDatHeader.CurrentVersion)
		{
			if (header.NumObjectsAndVersion == ModernIndexVersion)
			{
				throw new InvalidDataException($"plugin.dat is a newer OpenLoco object index (version {ModernIndexVersion}); only the vanilla Locomotion index (version {PluginDatHeader.CurrentVersion}) is supported");
			}

			throw new InvalidDataException($"Unsupported plugin.dat version {header.Version}; expected {PluginDatHeader.CurrentVersion}");
		}

		var entriesEnd = (ulong)PluginDatHeader.StructLength + header.FileSize;
		if (entriesEnd > (ulong)data.Length)
		{
			throw new InvalidDataException($"plugin.dat is truncated: header declares {header.FileSize} entry byte(s) ({entriesEnd} bytes total), file is {data.Length} bytes");
		}

		var entriesSpan = data.Slice(PluginDatHeader.StructLength, (int)header.FileSize);
		var maxEntries = entriesSpan.Length / PluginDatEntry.MinimumLength;
		var entries = new List<PluginDatEntry>((int)Math.Min(header.ObjectCount, (uint)maxEntries));
		var offset = 0;
		while (offset < entriesSpan.Length)
		{
			entries.Add(PluginDatEntry.Read(entriesSpan, ref offset));
		}

		return new PluginDatFile
		{
			Header = header,
			Entries = entries,
			TrailingData = data[(int)entriesEnd..].ToArray(),
		};
	}

	public static PluginDatFile ReadFile(string path)
		=> Read(File.ReadAllBytes(path));

	public byte[] Write()
	{
		var entriesLength = Entries.Sum(x => x.SerializedLength);
		var bytes = new byte[PluginDatHeader.StructLength + entriesLength + TrailingData.Length];
		var entryCount = (uint)Entries.Count;
		var header = Header with
		{
			NumObjectsAndVersion = PluginDatHeader.VersionMarker | (entryCount & PluginDatHeader.ObjectCountMask),
			FileSize = (uint)entriesLength,
			NumObjects = entryCount == Header.ObjectCount ? Header.NumObjects : entryCount,
		};
		header.Write(bytes);

		var offset = PluginDatHeader.StructLength;
		foreach (var entry in Entries)
		{
			entry.Write(bytes.AsSpan(offset, entry.SerializedLength));
			offset += entry.SerializedLength;
		}

		TrailingData.CopyTo(bytes, offset);
		return bytes;
	}

	public void WriteFile(string path)
		=> File.WriteAllBytes(path, Write());
}