using System.Buffers.Binary;
using System.Text;
using Dat.Types.Scores;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class ScoresSerializationTests
{
	const int HeaderLength = ScoresHeader.StructLength;
	const int EntryLength = ScenarioIndexEntry.StructLength;

	[Test]
	public void Header_RoundTripsVersionFileCountAndSize()
	{
		var header = ScoresHeader.Create(numFiles: 0x000123, totalFileSize: 0x1122334455667788, numScenarios: 4);

		var bytes = header.ToBytes();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(HeaderLength));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes), Is.EqualTo(0x01000123u));
			Assert.That(BinaryPrimitives.ReadUInt64LittleEndian(bytes.AsSpan(4)), Is.EqualTo(0x1122334455667788ul));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x0C)), Is.EqualTo(4u));

			var parsed = ScoresHeader.Read(bytes);
			Assert.That(parsed.Version, Is.EqualTo(1));
			Assert.That(parsed.NumFiles, Is.EqualTo(0x123));
			Assert.That(parsed.TotalFileSize, Is.EqualTo(0x1122334455667788ul));
			Assert.That(parsed.NumScenarios, Is.EqualTo(4u));
		}
	}

	[Test]
	public void Entry_ReadsAndWritesAllFieldsAtExpectedOffsets()
	{
		var entry = new ScenarioIndexEntry
		{
			Filename = "SCENARIO.DAT",
			Category = 3,
			NumCompetingCompanies = 5,
			CompetingCompanyDelay = 2,
			StartYear = 1930,
			CompletedMonths = 120,
			ScenarioName = "Test Scenario",
			Description = "A description",
			Flags = ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.Completed | ScenarioIndexFlags.HasPreviewImage,
			HighscoreName = "Player",
			Objective = "Deliver 100 passengers",
			Currency = new OpenLocoObjectHeader
			{
				Flags = 0x12345678,
				Name = "GBP",
				Checksum = 0xDEADBEEF,
			},
		};
		entry.Padding[0] = 0xA5;
		entry.Padding[^1] = 0x5A;
		entry.Preview[0] = 1;
		entry.Preview[5000] = 200;
		entry.Preview[^1] = 255;

		var bytes = entry.ToBytes();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(EntryLength));
			Assert.That(bytes[ScenarioIndexEntry.CategoryOffset], Is.EqualTo(3));
			Assert.That(bytes[ScenarioIndexEntry.NumCompetingCompaniesOffset], Is.EqualTo(5));
			Assert.That(bytes[ScenarioIndexEntry.CompetingCompanyDelayOffset], Is.EqualTo(2));
			Assert.That(bytes[ScenarioIndexEntry.PaddingOffset], Is.EqualTo(0xA5));
			Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ScenarioIndexEntry.StartYearOffset)), Is.EqualTo(1930));
			Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(ScenarioIndexEntry.CompletedMonthsOffset)), Is.EqualTo(120));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(ScenarioIndexEntry.FlagsOffset)), Is.EqualTo(0x7u));
			Assert.That(bytes[ScenarioIndexEntry.PreviewOffset], Is.EqualTo(1));
			Assert.That(bytes[ScenarioIndexEntry.PreviewOffset + 5000], Is.EqualTo(200));
			Assert.That(bytes[^1], Is.EqualTo(255));
			Assert.That(Encoding.ASCII.GetString(bytes, ScenarioIndexEntry.ScenarioNameOffset, 13), Is.EqualTo("Test Scenario"));
		}

		var parsed = ScenarioIndexEntry.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Filename, Is.EqualTo("SCENARIO.DAT"));
			Assert.That(parsed.Category, Is.EqualTo(3));
			Assert.That(parsed.NumCompetingCompanies, Is.EqualTo(5));
			Assert.That(parsed.CompetingCompanyDelay, Is.EqualTo(2));
			Assert.That(parsed.Padding[0], Is.EqualTo(0xA5));
			Assert.That(parsed.Padding[^1], Is.EqualTo(0x5A));
			Assert.That(parsed.StartYear, Is.EqualTo(1930));
			Assert.That(parsed.CompletedMonths, Is.EqualTo(120));
			Assert.That(parsed.ScenarioName, Is.EqualTo("Test Scenario"));
			Assert.That(parsed.Description, Is.EqualTo("A description"));
			Assert.That(parsed.Flags, Is.EqualTo(ScenarioIndexFlags.Flag0 | ScenarioIndexFlags.Completed | ScenarioIndexFlags.HasPreviewImage));
			Assert.That(parsed.IsFlag0Set, Is.True);
			Assert.That(parsed.IsCompleted, Is.True);
			Assert.That(parsed.HasPreviewImage, Is.True);
			Assert.That(parsed.HighscoreName, Is.EqualTo("Player"));
			Assert.That(parsed.Objective, Is.EqualTo("Deliver 100 passengers"));
			Assert.That(parsed.Currency.Flags, Is.EqualTo(0x12345678u));
			Assert.That(parsed.Currency.Name, Is.EqualTo("GBP"));
			Assert.That(parsed.Currency.Checksum, Is.EqualTo(0xDEADBEEFu));
			Assert.That(parsed.Preview[0], Is.EqualTo(1));
			Assert.That(parsed.Preview[5000], Is.EqualTo(200));
			Assert.That(parsed.Preview[^1], Is.EqualTo(255));
			Assert.That(parsed.ToBytes(), Is.EqualTo(bytes));
		}
	}

	[Test]
	public void File_RoundTrip_PreservesRawBytesIncludingPaddingStringsPreviewAndTrailingData()
	{
		var rawEntry = new byte[EntryLength];
		new Random(12345).NextBytes(rawEntry);
		var raw = new byte[HeaderLength + EntryLength + 3];
		ScoresHeader.Create(numFiles: 7, totalFileSize: 0x0102030405060708, numScenarios: 1).Write(raw);
		rawEntry.CopyTo(raw, HeaderLength);
		raw[^3] = 0xAA;
		raw[^2] = 0xBB;
		raw[^1] = 0xCC;

		var parsed = ScoresFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Scenarios, Has.Count.EqualTo(1));
			Assert.That(parsed.TrailingData, Is.EqualTo(new byte[] { 0xAA, 0xBB, 0xCC }));
			Assert.That(parsed.Write(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void File_ZeroScenarios_RoundTrips()
	{
		var raw = ScoresHeader.Create(numFiles: 3, totalFileSize: 2048, numScenarios: 0).ToBytes();

		var parsed = ScoresFile.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Scenarios, Is.Empty);
			Assert.That(parsed.TrailingData, Is.Empty);
			Assert.That(parsed.Header.NumFiles, Is.EqualTo(3));
			Assert.That(parsed.Header.TotalFileSize, Is.EqualTo(2048ul));
			Assert.That(parsed.Write(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void File_Write_UpdatesScenarioCountInHeader()
	{
		var file = new ScoresFile
		{
			Header = ScoresHeader.Create(numFiles: 2, totalFileSize: 100, numScenarios: 0),
			Scenarios =
			[
				new ScenarioIndexEntry { ScenarioName = "One" },
				new ScenarioIndexEntry { ScenarioName = "Two" },
			],
		};

		var bytes = file.Write();
		var reparsed = ScoresFile.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(HeaderLength + (2 * EntryLength)));
			Assert.That(reparsed.Header.NumScenarios, Is.EqualTo(2));
			Assert.That(reparsed.Scenarios.Select(s => s.ScenarioName), Is.EqualTo(new[] { "One", "Two" }));
		}
	}

	[Test]
	public void Read_TruncatedHeader_Throws()
	{
		Assert.That(() => ScoresFile.Read(new byte[HeaderLength - 1]), Throws.TypeOf<InvalidDataException>());
		Assert.That(() => ScoresHeader.Read(new byte[HeaderLength - 1]), Throws.TypeOf<InvalidDataException>());
	}

	[Test]
	public void Read_UnsupportedVersion_Throws()
	{
		var raw = ScoresHeader.Create(numFiles: 1, totalFileSize: 0, numScenarios: 0).ToBytes();
		raw[3] = 2;

		Assert.That(() => ScoresFile.Read(raw), Throws.TypeOf<InvalidDataException>().With.Message.Contains("version"));
	}

	[Test]
	public void Read_ScenarioCountExceedingFileCount_Throws()
	{
		var raw = ScoresHeader.Create(numFiles: 1, totalFileSize: 0, numScenarios: 2).ToBytes();

		Assert.That(() => ScoresFile.Read(raw), Throws.TypeOf<InvalidDataException>().With.Message.Contains("inconsistent"));
	}

	[Test]
	public void Read_TruncatedEntry_ThrowsBeforeAllocating()
	{
		var raw = new byte[HeaderLength + EntryLength - 1];
		ScoresHeader.Create(numFiles: 1, totalFileSize: 0, numScenarios: 1).Write(raw);

		Assert.That(() => ScoresFile.Read(raw), Throws.TypeOf<InvalidDataException>().With.Message.Contains("truncated"));
	}

	[Test]
	public void Read_HugeScenarioCount_ThrowsInsteadOfAllocating()
	{
		var raw = ScoresHeader.Create(numFiles: 0x00FFFFFF, totalFileSize: 0, numScenarios: 0x00FFFFFF).ToBytes();

		Assert.That(() => ScoresFile.Read(raw), Throws.TypeOf<InvalidDataException>().With.Message.Contains("truncated"));
	}

	[Test]
	public void Read_TruncatedEntryRecord_Throws()
		=> Assert.That(() => ScenarioIndexEntry.Read(new byte[EntryLength - 1]), Throws.TypeOf<InvalidDataException>());

	[Test]
	public void Write_TooSmallDestination_Throws()
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.That(() => ScoresHeader.Create(0, 0).Write(new byte[HeaderLength - 1]), Throws.TypeOf<ArgumentException>());
			Assert.That(() => new ScenarioIndexEntry().Write(new byte[EntryLength - 1]), Throws.TypeOf<ArgumentException>());
			Assert.That(() => new OpenLocoObjectHeader().Write(new byte[OpenLocoObjectHeader.StructLength - 1]), Throws.TypeOf<ArgumentException>());
		}
	}

	[Test]
	public void Strings_DecodeUtf8AndLatin1AndPreserveRawBytesAfterNul()
	{
		var raw = new byte[EntryLength];
		"Scénario €"u8.CopyTo(raw.AsSpan(ScenarioIndexEntry.ScenarioNameOffset));
		raw[ScenarioIndexEntry.DescriptionOffset] = 0xE9;
		raw[ScenarioIndexEntry.DescriptionOffset + 1] = 0x41;
		raw[ScenarioIndexEntry.HighscoreNameOffset] = (byte)'A';
		raw[ScenarioIndexEntry.HighscoreNameOffset + 1] = (byte)'B';
		raw[ScenarioIndexEntry.HighscoreNameOffset + 2] = 0;
		raw[ScenarioIndexEntry.HighscoreNameOffset + 3] = (byte)'X';
		raw[ScenarioIndexEntry.HighscoreNameOffset + 4] = (byte)'Y';

		var entry = ScenarioIndexEntry.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.ScenarioName, Is.EqualTo("Scénario €"));
			Assert.That(entry.Description, Is.EqualTo("éA"));
			Assert.That(entry.HighscoreName, Is.EqualTo("AB"));
			Assert.That(entry.HighscoreNameBytes[3], Is.EqualTo((byte)'X'));
			Assert.That(entry.HighscoreNameBytes[4], Is.EqualTo((byte)'Y'));
			Assert.That(entry.ToBytes(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void Strings_FullBufferWithoutNul_DecodesAllBytesAndRoundTrips()
	{
		var raw = new byte[EntryLength];
		raw.AsSpan(ScenarioIndexEntry.FilenameOffset, ScenarioIndexEntry.FilenameLength).Fill((byte)'Q');

		var entry = ScenarioIndexEntry.Read(raw);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.Filename, Has.Length.EqualTo(ScenarioIndexEntry.FilenameLength));
			Assert.That(entry.Filename, Is.EqualTo(new string('Q', ScenarioIndexEntry.FilenameLength)));
			Assert.That(entry.ToBytes(), Is.EqualTo(raw));
		}
	}

	[Test]
	public void Strings_EncodeTruncatesWithoutSplittingUtf8SequenceAndClearsOldBytes()
	{
		var entry = new ScenarioIndexEntry
		{
			ScenarioName = new string('é', 64),
			Filename = "LONGNAME",
		};
		entry.Filename = "A";
		entry.Description = null!;
		entry.Objective = "";

		using (Assert.EnterMultipleScope())
		{
			// 64-byte buffer reserves one byte for the NUL terminator: max 63 bytes = 31 complete 2-byte characters.
			Assert.That(entry.ScenarioName, Is.EqualTo(new string('é', 31)));
			Assert.That(entry.ScenarioNameBytes[62], Is.EqualTo(0));
			Assert.That(entry.Filename, Is.EqualTo("A"));
			Assert.That(entry.FilenameBytes.Skip(1).All(b => b == 0), Is.True);
			Assert.That(entry.Description, Is.Empty);
			Assert.That(entry.DescriptionBytes.All(b => b == 0), Is.True);
			Assert.That(entry.Objective, Is.Empty);
		}
	}

	[Test]
	public void Strings_EncodeReservesLastByteForTerminator()
	{
		var entry = new ScenarioIndexEntry
		{
			ScenarioName = new string('X', 100),
			Filename = new string('A', 258),
		};

		using (Assert.EnterMultipleScope())
		{
			Assert.That(entry.ScenarioName, Has.Length.EqualTo(ScenarioIndexEntry.ScenarioNameLength - 1));
			Assert.That(entry.ScenarioNameBytes[^1], Is.EqualTo(0));
			Assert.That(entry.Filename, Has.Length.EqualTo(ScenarioIndexEntry.FilenameLength - 1));
			Assert.That(entry.FilenameBytes[^1], Is.EqualTo(0));
		}
	}

	[Test]
	public void OpenLocoObjectHeader_RoundTripsAndTruncatesName()
	{
		var header = new OpenLocoObjectHeader
		{
			Flags = 0xAABBCCDD,
			Name = "GBP",
			Checksum = 0x11223344,
		};

		var bytes = header.ToBytes();
		var parsed = OpenLocoObjectHeader.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(OpenLocoObjectHeader.StructLength));
			Assert.That(bytes[4], Is.EqualTo((byte)'G'));
			Assert.That(bytes[7], Is.EqualTo(0));
			Assert.That(parsed.Flags, Is.EqualTo(0xAABBCCDDu));
			Assert.That(parsed.Name, Is.EqualTo("GBP"));
			Assert.That(parsed.Checksum, Is.EqualTo(0x11223344u));
			Assert.That(parsed.ToBytes(), Is.EqualTo(bytes));
		}

		parsed.Name = "TOOLONG123";
		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Name, Is.EqualTo("TOOLONG"));
			Assert.That(parsed.NameBytes, Has.Length.EqualTo(OpenLocoObjectHeader.NameLength));
			Assert.That(parsed.NameBytes[^1], Is.EqualTo(0));
		}

		parsed.NameBytes = [1, 2, 3, 4, 5, 6, 7, 8, 9];
		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.NameBytes, Has.Length.EqualTo(OpenLocoObjectHeader.NameLength));
			Assert.That(parsed.NameBytes[^1], Is.EqualTo(8));
			Assert.That(() => OpenLocoObjectHeader.Read(new byte[OpenLocoObjectHeader.StructLength - 1]), Throws.TypeOf<InvalidDataException>());
		}
	}

	[Test]
	public void File_WriteFileAndReadFile_RoundTrip()
	{
		var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.dat");
		var file = new ScoresFile
		{
			Header = ScoresHeader.Create(numFiles: 1, totalFileSize: 42, numScenarios: 0),
			Scenarios = [new ScenarioIndexEntry { ScenarioName = "Disk Scenario", Filename = "disk.dat" }],
		};
		var expected = file.Write();

		try
		{
			file.WriteFile(path);
			var actual = ScoresFile.ReadFile(path).Write();

			Assert.That(actual, Is.EqualTo(expected));
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}
}
