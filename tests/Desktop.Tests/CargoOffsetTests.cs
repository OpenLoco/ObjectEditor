using Dat.FileParsing;
using Definitions.ObjectModels.Objects.Shared;
using Definitions.ObjectModels.Types;
using NUnit.Framework;

namespace Dat.Tests;

[TestFixture]
public class CargoOffsetTests
{
	[Test]
	public void CargoOffsetGroups_RoundTrip_PreservesZIncludingEmptyGroups()
	{
		var groups = new CargoOffsetGroup[16];
		for (var i = 0; i < groups.Length; ++i)
		{
			groups[i] = new CargoOffsetGroup { Z = (sbyte)(i - 8), Offsets = [] };
		}

		groups[3] = new CargoOffsetGroup
		{
			Z = 5,
			Offsets =
			[
				new CargoOffset { A = new Pos3 { X = -2, Y = 2, Z = 5 }, B = new Pos3 { X = 3, Y = -4, Z = 5 } },
				new CargoOffset { A = new Pos3 { X = 6, Y = 7, Z = 5 }, B = new Pos3 { X = -8, Y = 9, Z = 5 } },
			],
		};

		using var stream = new MemoryStream();
		using (var bw = new LocoBinaryWriter(stream))
		{
			bw.WriteCargoOffsetGroups(groups, groups.Length);
		}

		stream.Position = 0;
		using var br = new LocoBinaryReader(stream);
		var result = new CargoOffsetGroup[groups.Length];
		for (var i = 0; i < result.Length; ++i)
		{
			result[i] = br.ReadCargoOffsetGroup();
		}

		Assert.That(stream.Position, Is.EqualTo(stream.Length));
		for (var i = 0; i < groups.Length; ++i)
		{
			Assert.That(result[i].Z, Is.EqualTo(groups[i].Z), $"group {i} Z");
			Assert.That(result[i].Offsets, Has.Length.EqualTo(groups[i].Offsets.Length), $"group {i} offset count");
		}

		for (var i = 0; i < groups[3].Offsets.Length; ++i)
		{
			Assert.Multiple(() =>
			{
				Assert.That(result[3].Offsets[i].A.X, Is.EqualTo(groups[3].Offsets[i].A.X));
				Assert.That(result[3].Offsets[i].A.Y, Is.EqualTo(groups[3].Offsets[i].A.Y));
				Assert.That(result[3].Offsets[i].A.Z, Is.EqualTo(groups[3].Offsets[i].A.Z));
				Assert.That(result[3].Offsets[i].B.X, Is.EqualTo(groups[3].Offsets[i].B.X));
				Assert.That(result[3].Offsets[i].B.Y, Is.EqualTo(groups[3].Offsets[i].B.Y));
				Assert.That(result[3].Offsets[i].B.Z, Is.EqualTo(groups[3].Offsets[i].B.Z));
			});
		}
	}

	[Test]
	public void CargoOffsets_EmptyGroups_RoundTripWithoutThrowing()
	{
		var offsets = new CargoOffset[4][][];
		for (var i = 0; i < offsets.Length; ++i)
		{
			offsets[i] = new CargoOffset[4][];
			for (var j = 0; j < offsets[i].Length; ++j)
			{
				offsets[i][j] = [];
			}
		}

		using var stream = new MemoryStream();
		using (var bw = new LocoBinaryWriter(stream))
		{
			bw.WriteCargoOffsets(offsets);
		}

		stream.Position = 0;
		using var br = new LocoBinaryReader(stream);
		var result = br.ReadCargoOffsets();

		Assert.That(stream.Position, Is.EqualTo(stream.Length));
		Assert.That(result, Has.Length.EqualTo(4));
		foreach (var rotation in result)
		{
			Assert.That(rotation, Has.Length.EqualTo(4));
			foreach (var group in rotation)
			{
				Assert.That(group, Is.Empty);
			}
		}
	}

	[Test]
	public void CargoOffsets_RaggedInput_DoesNotThrow()
	{
		var offsets = new CargoOffset[1][][];

		using var stream = new MemoryStream();
		using (var bw = new LocoBinaryWriter(stream))
		{
			Assert.DoesNotThrow(() => bw.WriteCargoOffsets(offsets));
		}

		Assert.That(stream.Length, Is.GreaterThan(0));
	}
}
