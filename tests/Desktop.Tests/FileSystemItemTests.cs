using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using Gui.Models;
using NUnit.Framework;
using System;
using System.IO;
using UniqueObjectId = System.UInt64;

namespace Tests;

[TestFixture]
public class FileSystemItemTests
{
	string tempFile = null!;

	[SetUp]
	public void CreateTempFile()
	{
		tempFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.dat");
		File.WriteAllBytes(tempFile, [1, 2, 3]);
	}

	[TearDown]
	public void DeleteTempFile()
	{
		if (File.Exists(tempFile))
		{
			File.Delete(tempFile);
		}
	}

	[Test]
	public void WithFile_PointsAtTheNewFileAndRefreshesDates()
	{
		var original = new FileSystemItem("ORIGINAL", @"C:\objdata\ORIGINAL.DAT", null, new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 2), FileLocation.Local);

		var updated = original.WithFile(tempFile);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(updated.FileName, Is.EqualTo(tempFile));
			Assert.That(updated.CreatedDate, Is.EqualTo(DateOnly.FromDateTime(File.GetCreationTimeUtc(tempFile))));
			Assert.That(updated.ModifiedDate, Is.EqualTo(DateOnly.FromDateTime(File.GetLastWriteTimeUtc(tempFile))));
		}
	}

	[Test]
	public void WithFile_PreservesEverythingElse()
	{
		var original = new FileSystemItem(
			"DISPLAY",
			@"C:\objdata\ORIGINAL.DAT",
			(UniqueObjectId)42,
			new DateOnly(2000, 1, 1),
			new DateOnly(2000, 1, 2),
			FileLocation.Local,
			ObjectSource.Custom,
			ObjectType.Vehicle,
			VehicleType.Train)
		{
			DatChecksum = 0xDEADBEEF,
			xxHash3 = 0x1234567890ABCDEF,
		};

		var updated = original.WithFile(tempFile);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(updated.DisplayName, Is.EqualTo(original.DisplayName));
			Assert.That(updated.Id, Is.EqualTo(original.Id));
			Assert.That(updated.FileLocation, Is.EqualTo(original.FileLocation));
			Assert.That(updated.ObjectSource, Is.EqualTo(original.ObjectSource));
			Assert.That(updated.ObjectType, Is.EqualTo(original.ObjectType));
			Assert.That(updated.VehicleType, Is.EqualTo(original.VehicleType));
			Assert.That(updated.DatChecksum, Is.EqualTo(original.DatChecksum));
			Assert.That(updated.xxHash3, Is.EqualTo(original.xxHash3));
		}
	}

	[Test]
	public void WithFile_DoesNotMutateTheOriginal()
	{
		var original = new FileSystemItem("ORIGINAL", @"C:\objdata\ORIGINAL.DAT", null, new DateOnly(2000, 1, 1), new DateOnly(2000, 1, 2), FileLocation.Local);

		_ = original.WithFile(tempFile);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(original.FileName, Is.EqualTo(@"C:\objdata\ORIGINAL.DAT"));
			Assert.That(original.CreatedDate, Is.EqualTo(new DateOnly(2000, 1, 1)));
			Assert.That(original.ModifiedDate, Is.EqualTo(new DateOnly(2000, 1, 2)));
		}
	}
}
