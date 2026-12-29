using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Dat.Types.Plugin;
using Dat.Types.Scores;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class Plugin2DatSerializationTests
{
	static PluginDatEntry Entry(byte type, string filename, string displayName)
		=> new()
		{
			Header = new OpenLocoObjectHeader { Flags = type, Name = displayName, Checksum = 0x12345678 },
			Filename = filename,
			DisplayName = displayName,
			DecodedFileSize = 0x200,
			NumImages = 3,
		};

	static byte[] ValidIndexBytes(int entryCount = 3)
		=> new PluginDatFile
		{
			Header = PluginDatHeader.Create((uint)entryCount, 12345, 0xAC45F7FE, fileSize: 0),
			Entries = Enumerable.Range(0, entryCount)
				.Select(i => Entry(23, $"OBJ{i}.DAT", $"Object {i}"))
				.ToList(),
		}.Write();

	[Test]
	public void Empty_IsClassifiedAsEmpty()
	{
		var file = Plugin2DatFile.Read([]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Empty));
			Assert.That(file.IsEmpty, Is.True);
			Assert.That(file.ByteCount, Is.EqualTo(0));
			Assert.That(file.TextPreview, Is.EqualTo(string.Empty));
			Assert.That(file.HasIndex, Is.False);
			Assert.That(file.ParseError, Is.Null);
			Assert.That(file.BuildHexDump(), Is.EqualTo(string.Empty));
			Assert.That(file.Write(), Is.Empty);
		}
	}

	[Test]
	public void TextMarker_IsClassifiedAsTextAndPreservesBytes()
	{
		var raw = new byte[] { 0x31, 0x20, 0x0D, 0x0A };

		var file = Plugin2DatFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Text));
			Assert.That(file.IsEmpty, Is.False);
			Assert.That(file.ByteCount, Is.EqualTo(4));
			Assert.That(file.TextPreview, Is.EqualTo("1 \r\n"));
			Assert.That(file.HasIndex, Is.False);
			Assert.That(file.ParseError, Is.Null);
			Assert.That(file.Write(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void ValidIndex_IsParsedAsObjectIndex()
	{
		var raw = ValidIndexBytes();

		var file = Plugin2DatFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.ObjectIndex));
			Assert.That(file.HasIndex, Is.True);
			Assert.That(file.ParseError, Is.Null);
			Assert.That(file.Index, Is.Not.Null);
			Assert.That(file.Index!.Entries, Has.Count.EqualTo(3));
			Assert.That(file.Index.Entries[1].DisplayName, Is.EqualTo("Object 1"));
			Assert.That(file.Write(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void InvalidBinary_ReportsParseErrorAndPreservesBytes()
	{
		var raw = Enumerable.Repeat((byte)0xAA, 32).ToArray();

		var file = Plugin2DatFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Unknown));
			Assert.That(file.HasIndex, Is.False);
			Assert.That(file.ParseError, Is.Not.Null.And.Not.Empty);
			Assert.That(file.ParseError, Does.Contain("plugin.dat"));
			Assert.That(file.TextPreview, Is.Not.Empty);
			Assert.That(file.Write(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void ShortBinary_IsUnknownWithoutParseError()
	{
		var file = Plugin2DatFile.Read([0, 1, 2, 3]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Unknown));
			Assert.That(file.HasIndex, Is.False);
			Assert.That(file.ParseError, Is.Null);
			Assert.That(file.BuildHexDump(), Does.Contain("0000  00 01 02 03"));
			Assert.That(file.BuildHexDump(), Does.Contain("|....|"));
		}
	}

	[Test]
	public void InvalidUtf8_FallsBackToLatin1Preview()
	{
		var file = Plugin2DatFile.Read([0xE9, (byte)'A']);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Unknown));
			Assert.That(file.TextPreview, Is.EqualTo("\u00E9A"));
			Assert.That(file.ParseError, Is.Null);
		}
	}

	[Test]
	public void LongTextPreview_IsTruncated()
	{
		var raw = Encoding.ASCII.GetBytes(new string('A', 5000));

		var file = Plugin2DatFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Text));
			Assert.That(file.TextPreview, Has.Length.EqualTo(4097));
			Assert.That(file.TextPreview, Does.EndWith("\u2026"));
			Assert.That(file.ParseError, Is.Null);
		}
	}

	[Test]
	public void ModernOpenLocoIndex_ReportsUnsupportedVersion()
	{
		var raw = new byte[PluginDatHeader.StructLength];
		BinaryPrimitives.WriteUInt32LittleEndian(raw, 5);

		var file = Plugin2DatFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(file.Kind, Is.EqualTo(Plugin2DatKind.Unknown));
			Assert.That(file.HasIndex, Is.False);
			Assert.That(file.ParseError, Does.Contain("version 5"));
		}
	}

	[Test]
	public void HexDump_FormatsLinesAndAscii()
	{
		var shortDump = Plugin2DatFile.Read([0x41, 0x42, 0x43]).BuildHexDump();
		Assert.That(shortDump, Does.Contain("0000  41 42 43"));
		Assert.That(shortDump, Does.Contain("|ABC|"));

		var printableDump = Plugin2DatFile.Read([0x00, 0x7F, 0x20, 0x7E]).BuildHexDump();
		Assert.That(printableDump, Does.Contain("0000  00 7F 20 7E"));
		Assert.That(printableDump, Does.Contain("|.. ~|"));
	}

	[Test]
	public void HexDump_TruncatesAtMaxBytes()
	{
		var raw = Enumerable.Repeat((byte)0xAA, 5000).ToArray();
		var file = Plugin2DatFile.Read(raw);

		var dump = file.BuildHexDump();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(dump, Does.Contain("0000  AA AA"));
			Assert.That(dump, Does.Contain("0FF0  AA AA"));
			Assert.That(dump, Does.Not.Contain("1000"));
			Assert.That(dump, Does.EndWith("... 904 more byte(s) not shown"));
		}

		var limited = file.BuildHexDump(maxBytes: 16);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(limited, Does.Contain("0000  AA AA"));
			Assert.That(limited, Does.Not.Contain("0010"));
			Assert.That(limited, Does.EndWith("... 4984 more byte(s) not shown"));
		}

		var none = file.BuildHexDump(maxBytes: 0);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(none, Does.Not.Contain("0000"));
			Assert.That(none, Does.EndWith("... 5000 more byte(s) not shown"));
		}
	}

	[Test]
	public void ReadFile_And_WriteFile_RoundTrip()
	{
		var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.dat");
		try
		{
			var raw = ValidIndexBytes(2);
			File.WriteAllBytes(path, raw);

			var file = Plugin2DatFile.ReadFile(path);
			var outPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.dat");
			try
			{
				file.WriteFile(outPath);
				Assert.That(File.ReadAllBytes(outPath), Is.EqualTo(raw));
			}
			finally
			{
				if (File.Exists(outPath))
				{
					File.Delete(outPath);
				}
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
	public void ParsesRealLocomotionSamples()
	{
		const string plugin2Path = @"Q:\Games\Locomotion\LocomotionAssets\Data\plugin2.dat";
		const string pluginPath = @"Q:\Games\Locomotion\LocomotionAssets\Data\plugin.dat";
		if (!File.Exists(plugin2Path) || !File.Exists(pluginPath))
		{
			Assert.Ignore("Real plugin2.dat/plugin.dat samples not available");
		}

		var marker = Plugin2DatFile.ReadFile(plugin2Path);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(marker.Kind, Is.EqualTo(Plugin2DatKind.Text));
			Assert.That(marker.TextPreview, Is.EqualTo("1 \r\n"));
			Assert.That(marker.ByteCount, Is.EqualTo(4));
		}

		var indexBytes = File.ReadAllBytes(pluginPath);
		var index = Plugin2DatFile.Read(indexBytes);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(index.Kind, Is.EqualTo(Plugin2DatKind.ObjectIndex));
			Assert.That(index.Index, Is.Not.Null);
			Assert.That(index.Index!.Entries, Has.Count.EqualTo(544));
			Assert.That(index.Write(), Is.EqualTo(indexBytes));
		}
	}
}