using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace Dat.Types.Scores;

/// <summary>Helpers for the fixed-size raw <c>char[]</c> buffers stored in scores.dat files.</summary>
internal static class ScoresStringCodec
{
	static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>
	/// Decodes the bytes up to the first NUL. OpenLoco writes UTF-8, while original Locomotion files
	/// may contain single-byte characters, so fall back to Latin-1 when UTF-8 decoding fails.
	/// </summary>
	public static string Decode(ReadOnlySpan<byte> buffer)
	{
		var terminator = buffer.IndexOf((byte)0);
		var text = terminator >= 0 ? buffer[..terminator] : buffer;
		if (text.IsEmpty)
		{
			return string.Empty;
		}

		try
		{
			return StrictUtf8.GetString(text);
		}
		catch (DecoderFallbackException)
		{
			return Encoding.Latin1.GetString(text);
		}
	}

	/// <summary>Writes a NUL-terminated UTF-8 string into a fixed buffer, clearing any old contents.</summary>
	public static void Encode(string? value, Span<byte> destination)
	{
		destination.Clear();
		if (string.IsNullOrEmpty(value) || destination.IsEmpty)
		{
			return;
		}

		var encoded = Encoding.UTF8.GetBytes(value);
		var maxLength = destination.Length - 1;
		if (encoded.Length > maxLength)
		{
			// Don't leave a partial multi-byte sequence at the end of the truncated buffer.
			var length = maxLength;
			while (length > 0 && (encoded[length] & 0xC0) == 0x80)
			{
				length--;
			}
			encoded.AsSpan(0, length).CopyTo(destination);
			return;
		}

		encoded.CopyTo(destination);
	}
}

/// <summary>
/// OpenLoco's 16-byte ObjectHeader as used by ScenarioIndexEntry::currency. This is distinct from
/// ObjectEditor's DAT chunk ObjectHeader (which stores a Sawyer encoding and chunk length).
/// </summary>
public sealed class OpenLocoObjectHeader
{
	public const int StructLength = 0x10;
	public const int NameLength = 8;

	public uint Flags { get; set; }
	byte[] nameBytes = new byte[NameLength];
	public uint Checksum { get; set; }

	public byte[] NameBytes
	{
		get => nameBytes;
		set
		{
			nameBytes = new byte[NameLength];
			if (value != null)
			{
				value.AsSpan(0, Math.Min(value.Length, NameLength)).CopyTo(nameBytes);
			}
		}
	}

	public string Name
	{
		get => ScoresStringCodec.Decode(NameBytes);
		set => ScoresStringCodec.Encode(value, NameBytes);
	}

	public static OpenLocoObjectHeader Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < StructLength)
		{
			throw new InvalidDataException($"Object header was {data.Length} bytes, expected {StructLength}");
		}

		return new OpenLocoObjectHeader
		{
			Flags = BinaryPrimitives.ReadUInt32LittleEndian(data[0x00..]),
			NameBytes = data.Slice(0x04, NameLength).ToArray(),
			Checksum = BinaryPrimitives.ReadUInt32LittleEndian(data[0x0C..]),
		};
	}

	public void Write(Span<byte> destination)
	{
		if (destination.Length < StructLength)
		{
			throw new ArgumentException($"Destination must be at least {StructLength} bytes", nameof(destination));
		}

		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x00..], Flags);
		NameBytes.AsSpan(0, NameLength).CopyTo(destination[0x04..]);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[0x0C..], Checksum);
	}

	public byte[] ToBytes()
	{
		var bytes = new byte[StructLength];
		Write(bytes);
		return bytes;
	}
}
