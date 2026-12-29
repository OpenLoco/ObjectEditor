using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Dat.Types.Plugin;
using Dat.Types.Scores;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class PluginDatSerializationTests
{
	const int HeaderLength = PluginDatHeader.StructLength;

	static PluginDatEntry SampleEntry()
		=> new()
		{
			Header = new OpenLocoObjectHeader
			{
				Flags = 23u | (2u << 6),
				Name = "VEHICLE",
				Checksum = 0x11223344,
			},
			Filename = "VEH.DAT",
			DecodedFileSize = 0x1000,
			DisplayName = "Vehicle",
			NumImages = 12,
			Intelligence = 1,
			Aggressiveness = 2,
			Competitiveness = 3,
			Header3Padding = [1, 2, 3, 4, 5],
			RequiredObjects = [new OpenLocoObjectHeader { Flags = 0x77, Name = "REQ", Checksum = 0x34 }],
			AlsoLoadObjects = [new OpenLocoObjectHeader { Flags = 0x88, Name = "LOAD", Checksum = 0x56 }],
		};

	static PluginDatEntry EmptyEntry()
		=> new()
		{
			Header = new OpenLocoObjectHeader { Flags = 23u | (2u << 6), Name = "A", Checksum = 1 },
			Filename = "A.DAT",
			DisplayName = "A",
		};

	[Test]
	public void Header_RoundTripsVersionObjectCountAndSizes()
	{
		var header = PluginDatHeader.Create(0x123, 0x11223344, 0x55667788, fileSize: 100, storedNumObjects: 5);

		var bytes = header.ToBytes();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(HeaderLength));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes), Is.EqualTo(0x01000123u));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x04)), Is.EqualTo(0x11223344u));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x08)), Is.EqualTo(0x55667788u));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x0C)), Is.EqualTo(100u));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x10)), Is.EqualTo(5u));

			var parsed = PluginDatHeader.Read(bytes);
			Assert.That(parsed.Version, Is.EqualTo(1));
			Assert.That(parsed.ObjectCount, Is.EqualTo(0x123u));
			Assert.That(parsed.NumObjects, Is.EqualTo(5u));
			Assert.That(parsed.FileSize, Is.EqualTo(100u));
			Assert.That(parsed.TotalFileSize, Is.EqualTo(0x11223344u));
			Assert.That(parsed.DateHash, Is.EqualTo(0x55667788u));
		}
	}

	[Test]
	public void Header_CreateDefaultsStoredNumObjectsToObjectCount()
	{
		var header = PluginDatHeader.Create(7, 0, 0);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(header.ObjectCount, Is.EqualTo(7u));
			Assert.That(header.NumObjects, Is.EqualTo(7u));
			Assert.That(header.FileSize, Is.EqualTo(0u));
		}
	}

	[Test]
	public void Header_ThrowsOnShortBuffer()
	{
		Assert.That(
			() => PluginDatHeader.Read(new byte[HeaderLength - 1]),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat header was 19 bytes, expected 20"));

		Assert.That(
			() => PluginDatHeader.Create(0, 0, 0).Write(new byte[HeaderLength - 1]),
			Throws.TypeOf<ArgumentException>());
	}

	[Test]
	public void Entry_RoundTripsAllFields()
	{
		var entry = SampleEntry();

		var bytes = entry.ToBytes();
		var offset = 0;
		var parsed = PluginDatEntry.Read(bytes, ref offset);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(82));
			Assert.That(entry.SerializedLength, Is.EqualTo(82));
			Assert.That(offset, Is.EqualTo(bytes.Length));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes), Is.EqualTo(0x00000097u));
			Assert.That(Encoding.UTF8.GetString(bytes.AsSpan(4, 7)), Is.EqualTo("VEHICLE"));
			Assert.That(bytes[11], Is.EqualTo(0));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x0C)), Is.EqualTo(0x11223344u));
			Assert.That(Encoding.UTF8.GetString(bytes.AsSpan(16, 7)), Is.EqualTo("VEH.DAT"));
			Assert.That(bytes[23], Is.EqualTo(0));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24)), Is.EqualTo(0x1000u));
			Assert.That(Encoding.UTF8.GetString(bytes.AsSpan(28, 7)), Is.EqualTo("Vehicle"));
			Assert.That(bytes[35], Is.EqualTo(0));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(36)), Is.EqualTo(12u));
			Assert.That(bytes[40], Is.EqualTo(1));
			Assert.That(bytes[41], Is.EqualTo(2));
			Assert.That(bytes[42], Is.EqualTo(3));
			Assert.That(bytes.AsSpan(43, 5).ToArray(), Is.EqualTo(new byte[] { 1, 2, 3, 4, 5 }));
			Assert.That(bytes[48], Is.EqualTo(1));
			Assert.That(Encoding.UTF8.GetString(bytes.AsSpan(53, 3)), Is.EqualTo("REQ"));
			Assert.That(bytes[65], Is.EqualTo(1));
			Assert.That(Encoding.UTF8.GetString(bytes.AsSpan(70, 4)), Is.EqualTo("LOAD"));

			Assert.That(parsed.Header.Flags, Is.EqualTo(23u | (2u << 6)));
			Assert.That(parsed.Header.Name, Is.EqualTo("VEHICLE"));
			Assert.That(parsed.Header.Checksum, Is.EqualTo(0x11223344u));
			Assert.That(parsed.Filename, Is.EqualTo("VEH.DAT"));
			Assert.That(parsed.FilenameBytes, Is.EqualTo(Encoding.UTF8.GetBytes("VEH.DAT").Append((byte)0).ToArray()));
			Assert.That(parsed.DecodedFileSize, Is.EqualTo(0x1000u));
			Assert.That(parsed.DisplayName, Is.EqualTo("Vehicle"));
			Assert.That(parsed.NumImages, Is.EqualTo(12u));
			Assert.That(parsed.Intelligence, Is.EqualTo(1));
			Assert.That(parsed.Aggressiveness, Is.EqualTo(2));
			Assert.That(parsed.Competitiveness, Is.EqualTo(3));
			Assert.That(parsed.Header3Padding, Is.EqualTo(new byte[] { 1, 2, 3, 4, 5 }));
			Assert.That(parsed.RawObjectType, Is.EqualTo(23));
			Assert.That(parsed.SourceGame, Is.EqualTo(2));
			Assert.That(parsed.RequiredObjects, Has.Count.EqualTo(1));
			Assert.That(parsed.RequiredObjects[0].Name, Is.EqualTo("REQ"));
			Assert.That(parsed.RequiredObjects[0].Flags, Is.EqualTo(0x77u));
			Assert.That(parsed.RequiredObjects[0].Checksum, Is.EqualTo(0x34u));
			Assert.That(parsed.AlsoLoadObjects, Has.Count.EqualTo(1));
			Assert.That(parsed.AlsoLoadObjects[0].Name, Is.EqualTo("LOAD"));
			Assert.That(parsed.AlsoLoadObjects[0].Checksum, Is.EqualTo(0x56u));
			Assert.That(parsed.ToBytes(), Is.EqualTo(bytes));
		}
	}

	[Test]
	public void Entry_SerializesEmptyStringsAndDependencies()
	{
		var entry = EmptyEntry();

		var bytes = entry.ToBytes();
		var offset = 0;
		var parsed = PluginDatEntry.Read(bytes, ref offset);

		using (Assert.EnterMultipleScope())
		{
			// 16-byte header, "A.DAT\0", 4-byte decoded size, "A\0", 12-byte header 3 and two count bytes.
			Assert.That(bytes, Has.Length.EqualTo(42));
			Assert.That(parsed.RequiredObjects, Is.Empty);
			Assert.That(parsed.AlsoLoadObjects, Is.Empty);
			Assert.That(parsed.Header3Padding, Is.EqualTo(new byte[5]));
			Assert.That(parsed.ToBytes(), Is.EqualTo(bytes));
		}
	}

	[Test]
	public void Entry_StringSettersTerminateAndValidateNulBytes()
	{
		var entry = new PluginDatEntry
		{
			FilenameBytes = [(byte)'A', (byte)'B'],
			DisplayNameBytes = [0x41, 0x00, 0x42],
		};

		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.FilenameBytes, Is.EqualTo(new byte[] { 0x41, 0x42, 0x00 }));
			Assert.That(entry.Filename, Is.EqualTo("AB"));
			Assert.That(entry.DisplayNameBytes, Is.EqualTo(new byte[] { 0x41, 0x00, 0x42 }));
			Assert.That(entry.DisplayName, Is.EqualTo("A"));
		}

		entry.Filename = null!;
		entry.FilenameBytes = null!;
		Assert.That(entry.FilenameBytes, Is.EqualTo(new byte[] { 0x00 }));
		Assert.That(entry.Filename, Is.EqualTo(string.Empty));
	}

	[Test]
	public void Entry_DecodesLatin1DisplayNamesWhenUtf8IsInvalid()
	{
		var entry = new PluginDatEntry { DisplayNameBytes = [0x88, (byte)'A', 0x00] };

		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.DisplayName, Is.EqualTo("\u0088A"));
			Assert.That(entry.DisplayNameBytes, Is.EqualTo(new byte[] { 0x88, 0x41, 0x00 }));
		}
	}

	[Test]
	public void Entry_ThrowsOnTruncatedData()
	{
		Assert.That(
			() =>
			{
				var offset = 0;
				return PluginDatEntry.Read(new byte[10], ref offset);
			},
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated while reading object header at offset 0x0 (needed 16 byte(s), 10 available)"));

		Assert.That(
			() =>
			{
				var offset = 0;
				return PluginDatEntry.Read(new byte[16], ref offset);
			},
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated while reading object filename at offset 0x10: no data left"));

		Assert.That(
			() =>
			{
				var offset = 0;
				return PluginDatEntry.Read(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)'A', (byte)'B', (byte)'C' }, ref offset);
			},
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated while reading object filename: no NUL terminator before offset 0x13"));

		Assert.That(
			() =>
			{
				var offset = 0;
				return PluginDatEntry.Read(new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, (byte)'A', 0, 1, 0, 0, 0, (byte)'B', (byte)'C', (byte)'D' }, ref offset);
			},
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated while reading object display name: no NUL terminator before offset 0x19"));

		var bytes = EmptyEntry().ToBytes();
		Assert.That(
			() =>
			{
				var offset = 0;
				return PluginDatEntry.Read(bytes.AsSpan(0, bytes.Length - 1), ref offset);
			},
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated while reading also-load object count at offset 0x29 (needed 1 byte(s), 0 available)"));
	}

	[Test]
	public void Entry_EmptyStringsSerializeToMinimumLength()
	{
		var entry = new PluginDatEntry
		{
			Header = new OpenLocoObjectHeader { Flags = 23u | (2u << 6), Name = "A", Checksum = 1 },
			Filename = string.Empty,
			DisplayName = string.Empty,
		};

		var bytes = entry.ToBytes();
		var offset = 0;
		var parsed = PluginDatEntry.Read(bytes, ref offset);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(PluginDatEntry.MinimumLength));
			Assert.That(parsed.Filename, Is.EqualTo(string.Empty));
			Assert.That(parsed.DisplayName, Is.EqualTo(string.Empty));
			Assert.That(parsed.ToBytes(), Is.EqualTo(bytes));
		}
	}

	[Test]
	public void Entry_WriteThrowsWhenDestinationIsTooSmall()
	{
		var entry = EmptyEntry();
		Assert.That(
			() => entry.Write(new byte[entry.SerializedLength - 1]),
			Throws.TypeOf<ArgumentException>());
	}

	[Test]
	public void Entry_WriteRejectsMoreThan255Dependencies()
	{
		var required = new PluginDatEntry { RequiredObjects = Enumerable.Repeat(new OpenLocoObjectHeader(), 256).ToList() };
		Assert.That(
			() => required.Write(new byte[required.SerializedLength]),
			Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("An index entry cannot reference more than 255 required objects"));

		var alsoLoad = new PluginDatEntry { AlsoLoadObjects = Enumerable.Repeat(new OpenLocoObjectHeader(), 256).ToList() };
		Assert.That(
			() => alsoLoad.Write(new byte[alsoLoad.SerializedLength]),
			Throws.TypeOf<InvalidOperationException>().With.Message.EqualTo("An index entry cannot reference more than 255 also-load objects"));
	}

	[Test]
	public void File_RoundTripsEntriesAndTrailingData()
	{
		var file = new PluginDatFile
		{
			Header = PluginDatHeader.Create(2, 40616854, 0xAC45F7FE, fileSize: 0),
			Entries = [SampleEntry(), EmptyEntry()],
			TrailingData = [0xAA, 0xBB, 0xCC],
		};

		var bytes = file.Write();
		var parsed = PluginDatFile.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Header.Version, Is.EqualTo(1));
			Assert.That(parsed.Header.ObjectCount, Is.EqualTo(2u));
			Assert.That(parsed.Header.NumObjects, Is.EqualTo(2u));
			Assert.That(parsed.Header.TotalFileSize, Is.EqualTo(40616854u));
			Assert.That(parsed.Header.DateHash, Is.EqualTo(0xAC45F7FEu));
			Assert.That(parsed.Header.FileSize, Is.EqualTo(SampleEntry().SerializedLength + EmptyEntry().SerializedLength));
			Assert.That(parsed.Entries, Has.Count.EqualTo(2));
			Assert.That(parsed.Entries[0].DisplayName, Is.EqualTo("Vehicle"));
			Assert.That(parsed.Entries[1].DisplayName, Is.EqualTo("A"));
			Assert.That(parsed.TrailingData, Is.EqualTo(new byte[] { 0xAA, 0xBB, 0xCC }));
			Assert.That(parsed.Write(), Is.EqualTo(bytes));
		}
	}

	[Test]
	public void File_ZeroEntriesRoundTrips()
	{
		var raw = PluginDatHeader.Create(0, 0, 0).ToBytes();

		var parsed = PluginDatFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Entries, Is.Empty);
			Assert.That(parsed.TrailingData, Is.Empty);
			Assert.That(parsed.Write(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void File_WriteRecomputesHeaderEntryCountsAndSizes()
	{
		var file = new PluginDatFile
		{
			Header = PluginDatHeader.Create(3, 12345, 0xAC45F7FE, fileSize: 100, storedNumObjects: 5),
			Entries = [EmptyEntry(), SampleEntry()],
		};

		var parsed = PluginDatFile.Read(file.Write());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Header.ObjectCount, Is.EqualTo(2u));
			Assert.That(parsed.Header.NumObjects, Is.EqualTo(2u));
			Assert.That(parsed.Header.FileSize, Is.EqualTo(EmptyEntry().SerializedLength + SampleEntry().SerializedLength));
			Assert.That(parsed.Header.TotalFileSize, Is.EqualTo(12345u));
			Assert.That(parsed.Header.DateHash, Is.EqualTo(0xAC45F7FEu));
		}

		var stored = new PluginDatFile
		{
			Header = PluginDatHeader.Create(2, 12345, 0xAC45F7FE, fileSize: 100, storedNumObjects: 5),
			Entries = [EmptyEntry(), SampleEntry()],
		};

		var storedHeader = PluginDatFile.Read(stored.Write()).Header;
		using (Assert.EnterMultipleScope())
		{
			Assert.That(storedHeader.ObjectCount, Is.EqualTo(2u));
			Assert.That(storedHeader.NumObjects, Is.EqualTo(5u));
		}
	}

	[Test]
	public void File_ThrowsOnInvalidHeaderVersionAndLength()
	{
		Assert.That(
			() => PluginDatFile.Read(new byte[HeaderLength - 1]),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is 19 bytes, expected at least 20 for its header"));

		var wrongVersion = PluginDatHeader.Create(0, 0, 0).ToBytes();
		wrongVersion[3] = 2;
		Assert.That(
			() => PluginDatFile.Read(wrongVersion),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("Unsupported plugin.dat version 2; expected 1"));

		var modern = PluginDatHeader.Create(0, 0, 0).ToBytes();
		BinaryPrimitives.WriteUInt32LittleEndian(modern, 5);
		Assert.That(
			() => PluginDatFile.Read(modern),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is a newer OpenLoco object index (version 5); only the vanilla Locomotion index (version 1) is supported"));

		var truncated = PluginDatHeader.Create(1, 0, 0, fileSize: 100).ToBytes();
		Assert.That(
			() => PluginDatFile.Read(truncated),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated: header declares 100 entry byte(s) (120 bytes total), file is 20 bytes"));
	}

	[Test]
	public void File_ThrowsOnTruncatedEntryArea()
	{
		// The header declares an entry area that is present but too short for the entry it contains.
		var entry = EmptyEntry().ToBytes();
		var header = PluginDatHeader.Create(1, 0, 0, fileSize: (uint)(entry.Length - 2)).ToBytes();
		var raw = header.Concat(entry.AsSpan(0, entry.Length - 2).ToArray()).ToArray();

		Assert.That(
			() => PluginDatFile.Read(raw),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("plugin.dat is truncated while reading required object count at offset 0x28 (needed 1 byte(s), 0 available)"));
	}

	[Test]
	public void File_ReadsAndWritesFilesRoundTrip()
	{
		var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.dat");
		try
		{
			var file = new PluginDatFile
			{
				Header = PluginDatHeader.Create(1, 0, 0),
				Entries = [SampleEntry()],
			};

			file.WriteFile(path);
			var parsed = PluginDatFile.ReadFile(path);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parsed.Entries, Has.Count.EqualTo(1));
				Assert.That(parsed.Entries[0].Filename, Is.EqualTo("VEH.DAT"));
				Assert.That(parsed.Write(), Is.EqualTo(file.Write()));
			}
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}

	[Test]
	public void File_ParsesRealLocomotionSample()
	{
		const string path = @"Q:\Games\Locomotion\LocomotionAssets\Data\plugin.dat";
		if (!File.Exists(path))
		{
			Assert.Ignore("Real plugin.dat sample not available");
		}

		var bytes = File.ReadAllBytes(path);
		var parsed = PluginDatFile.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Header.Version, Is.EqualTo(1));
			Assert.That(parsed.Header.ObjectCount, Is.EqualTo(544u));
			Assert.That(parsed.Header.FileSize, Is.EqualTo(57575u));
			Assert.That(parsed.Entries, Has.Count.EqualTo(544));
			Assert.That(parsed.TrailingData, Is.Empty);
			Assert.That(parsed.Write(), Is.EqualTo(bytes));
		}
	}
}