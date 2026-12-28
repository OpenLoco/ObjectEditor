using Dat.Data;
using Dat.FileParsing;
using Dat.Types;
using Dat.Types.SCV5;
using NUnit.Framework;
using Logger = Common.Logging.Logger;

namespace Dat.Tests;

[TestFixture]
public class SCV5SerializationTests
{
	[TestCase(S5FileType.Scenario, ".sc5")]
	[TestCase(S5FileType.SavedGame, ".sv5")]
	public void LoadThenSave_PreservesBytes(S5FileType fileType, string extension)
		=> LoadThenSave_PreservesBytes(CreateS5FileBytes(fileType), extension);

	/// <summary>
	/// A save whose GeneralState::fixFlags is zero uses the GameStateType2 layout - this is the
	/// layout the Locomotion title-screen save (title.dat) uses, and is issue #256.
	/// </summary>
	[Test]
	public void LoadThenSave_GameStateType2_PreservesBytes()
		=> LoadThenSave_PreservesBytes(CreateS5FileBytes(S5FileType.SavedGame, type2GameState: true), ".sv5");

	[Test]
	public void Load_GameStateType2_SelectsGameStateSave2()
	{
		var inputBytes = CreateS5FileBytes(S5FileType.SavedGame, type2GameState: true);
		var inputPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sv5");
		try
		{
			File.WriteAllBytes(inputPath, inputBytes);

			var loaded = SawyerStreamReader.LoadSave(inputPath, new Logger());

			Assert.That(loaded, Is.Not.Null);
			Assert.That(loaded!.GameState, Is.InstanceOf<GameStateSave2>());
		}
		finally
		{
			if (File.Exists(inputPath))
			{
				File.Delete(inputPath);
			}
		}
	}

	[Test]
	public void Load_GameStateType1_SelectsGameStateSave1()
	{
		var inputBytes = CreateS5FileBytes(S5FileType.SavedGame);
		var inputPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sv5");
		try
		{
			File.WriteAllBytes(inputPath, inputBytes);

			var loaded = SawyerStreamReader.LoadSave(inputPath, new Logger());

			Assert.That(loaded, Is.Not.Null);
			Assert.That(loaded!.GameState, Is.InstanceOf<GameStateSave1>());
		}
		finally
		{
			if (File.Exists(inputPath))
			{
				File.Delete(inputPath);
			}
		}
	}

	/// <summary>
	/// Regression test for the message table, which used to be absent from GeneralStateSave
	/// entirely - it was read as nothing and written back as zeros.
	/// </summary>
	[Test]
	public void GeneralStateSave_RoundTripsMessages()
	{
		var raw = CreateSaveGameStateType2Raw();

		// message 0 starts at 0x13BA and is 0xD4 bytes
		var payload = Enumerable.Range(0, 0xD4).Select(i => (byte)(i + 1)).ToArray();
		payload.CopyTo(raw, 0x13BA);

		// last message starts at 0x13BA + 199 * 0xD4
		var lastPayload = Enumerable.Repeat((byte)0xAB, 0xD4).ToArray();
		lastPayload.CopyTo(raw, 0x13BA + (199 * 0xD4));

		var gs = ByteReader.ReadLocoStruct<GameStateSave2>(raw);

		Assert.Multiple(() =>
		{
			Assert.That(gs.GeneralState.Messages, Has.Length.EqualTo(Limits.kMaxMessages));
			Assert.That(gs.GeneralState.Messages[0].var_0, Is.EqualTo(payload).AsCollection);
			Assert.That(gs.GeneralState.Messages[199].var_0, Is.EqualTo(lastPayload).AsCollection);
			Assert.That(ByteWriter.WriteLocoStruct(gs).ToArray(), Is.EqualTo(raw).AsCollection);
		});
	}

	/// <summary>
	/// Regression test for the blob sub-structs (towns/industries/stations/etc), whose payload
	/// byte array used to be skipped by the reflection-based reader/writer and zero-filled.
	/// </summary>
	[Test]
	public void GameStateSave2_RoundTripsBlobStructs()
	{
		var raw = CreateSaveGameStateType2Raw();

		// first element of each GameStateSave2 array (offsets from OpenLoco's S5GameState.h).
		// GeneralState ends exactly at 0xB96C now that messages are 200 entries long.
		foreach (var offset in new[] { 0x090824, 0x09CB24, 0x0BF4A4, 0x1B3CA4, 0x424CA4, 0x430CA4 })
		{
			raw[offset] = 0x5A;
			raw[offset + 1] = 0xC3;
		}

		var gs = ByteReader.ReadLocoStruct<GameStateSave2>(raw);

		Assert.Multiple(() =>
		{
			Assert.That(gs.Towns[0].var_0[0], Is.EqualTo(0x5A));
			Assert.That(gs.Towns[0].var_0[1], Is.EqualTo(0xC3));
			Assert.That(gs.Industries[0].var_0[0], Is.EqualTo(0x5A));
			Assert.That(gs.Stations[0].var_0[0], Is.EqualTo(0x5A));
			Assert.That(gs.Entities[0].var_0[0], Is.EqualTo(0x5A));
			Assert.That(gs.Animations[0].var_0[0], Is.EqualTo(0x5A));
			Assert.That(gs.Waves[0].var_0[0], Is.EqualTo(0x5A));
			Assert.That(ByteWriter.WriteLocoStruct(gs).ToArray(), Is.EqualTo(raw).AsCollection);
		});
	}

	static void LoadThenSave_PreservesBytes(byte[] inputBytes, string extension)
	{
		var inputPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}{extension}");
		var outputPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}{extension}");
		try
		{
			File.WriteAllBytes(inputPath, inputBytes);

			var loaded = SawyerStreamReader.LoadSave(inputPath, new Logger());
			Assert.That(loaded, Is.Not.Null);

			File.WriteAllBytes(outputPath, loaded!.Write());

			var outputBytes = File.ReadAllBytes(outputPath);
			Assert.That(outputBytes, Is.EqualTo(inputBytes).AsCollection);
		}
		finally
		{
			if (File.Exists(inputPath))
			{
				File.Delete(inputPath);
			}

			if (File.Exists(outputPath))
			{
				File.Delete(outputPath);
			}
		}
	}

	static byte[] CreateS5FileBytes(S5FileType fileType, bool type2GameState = false)
	{
		var hasSaveDetails = fileType == S5FileType.SavedGame;
		List<(S5Header Header, SawyerEncoding Encoding, byte[] Data)> packedObjects = fileType == S5FileType.Scenario
			? [(new S5Header(0x13, "PACKOBJ1", 0x12345678), SawyerEncoding.RunLengthSingle, new byte[] { 1, 1, 2, 2, 3, 4, 4, 4 })]
			: [];

		var header = new S5FileHeader(
			fileType,
			hasSaveDetails ? HeaderFlags.HasSaveDetails : HeaderFlags.None,
			(ushort)packedObjects.Count,
			0x62262,
			0x62300,
			new byte[20]);

		var data = new List<byte>();
		data.AddRange(SawyerStreamWriter.WriteChunk(header, SawyerEncoding.Rotate).ToArray());

		if (hasSaveDetails)
		{
			data.AddRange(SawyerStreamWriter.WriteChunkCore(CreateSaveDetailsRaw(), SawyerEncoding.Rotate));
		}

		if (fileType == S5FileType.Scenario)
		{
			data.AddRange(SawyerStreamWriter.WriteChunkCore(CreateScenarioOptionsRaw(), SawyerEncoding.Rotate));
		}

		foreach (var (packedHeader, encoding, packedData) in packedObjects)
		{
			data.AddRange(packedHeader.Write().ToArray());
			data.AddRange(SawyerStreamWriter.WriteChunkCore(packedData, encoding));
		}

		data.AddRange(SawyerStreamWriter.WriteChunkCore(CreateRequiredObjectsRaw(), SawyerEncoding.Rotate));

		if (fileType == S5FileType.Scenario)
		{
			data.AddRange(SawyerStreamWriter.WriteChunkCore(CreateScenarioGameStateA(), SawyerEncoding.RunLengthSingle));
			data.AddRange(SawyerStreamWriter.WriteChunkCore(new byte[0x123480], SawyerEncoding.RunLengthSingle));
			data.AddRange(SawyerStreamWriter.WriteChunkCore(new byte[0x79D80], SawyerEncoding.RunLengthSingle));
		}
		else
		{
			data.AddRange(SawyerStreamWriter.WriteChunkCore(
				type2GameState ? CreateSaveGameStateType2Raw() : CreateSaveGameStateRaw(),
				SawyerEncoding.RunLengthSingle));
		}

		data.AddRange(SawyerStreamWriter.WriteChunkCore(CreateTileElementsRaw(), SawyerEncoding.RunLengthMulti));

		var checksum = (uint)data.Sum(x => x);
		data.AddRange(BitConverter.GetBytes(checksum));
		return [.. data];
	}

	static byte[] CreateSaveDetailsRaw()
	{
		var saveDetails = new byte[SaveDetails.StructLength];
		BitConverter.GetBytes((ushort)2).CopyTo(saveDetails, 0xC59C);
		BitConverter.GetBytes((ushort)1).CopyTo(saveDetails, 0xC59E);
		return saveDetails;
	}

	static byte[] CreateScenarioOptionsRaw()
	{
		var scenarioOptions = new byte[ScenarioOptions.StructLength];
		BitConverter.GetBytes((ushort)2).CopyTo(scenarioOptions, 0x41C4);
		BitConverter.GetBytes((ushort)1).CopyTo(scenarioOptions, 0x41C6);
		return scenarioOptions;
	}

	static byte[] CreateScenarioGameStateA()
	{
		var stateA = new byte[0xB96C];
		BitConverter.GetBytes((uint)GameStateFlags.TileManagerLoaded).CopyTo(stateA, 0x10);
		return stateA;
	}

	static byte[] CreateSaveGameStateRaw()
	{
		var saveState = new byte[0x4A0644];
		BitConverter.GetBytes((ushort)S5FixFlags.FixFlag0).CopyTo(saveState, 0x434);
		return saveState;
	}

	/// <summary>
	/// Builds a GameStateType2 buffer (the layout used by the title-screen save). A fixFlags of
	/// zero is what marks a save as "old format" and selects this layout when reading.
	/// </summary>
	static byte[] CreateSaveGameStateType2Raw()
	{
		var saveState = new byte[0x49EA24];
		BitConverter.GetBytes((ushort)S5FixFlags.None).CopyTo(saveState, 0x434);
		return saveState;
	}

	static byte[] CreateRequiredObjectsRaw()
	{
		var required = new byte[S5File.RequiredObjectsCount * S5Header.StructLength];
		var emptyHeader = ObjectManager.FillHeader.Write().ToArray();
		for (var i = 0; i < S5File.RequiredObjectsCount; i++)
		{
			emptyHeader.CopyTo(required, i * S5Header.StructLength);
		}
		return required;
	}

	static byte[] CreateTileElementsRaw()
		=> [
			0x00, 0x80, 0x05, 0x05, 0x03, 0x00, 0x02, 0x00,
			0x06, 0x80, 0x06, 0x06, 0x01, 0x12, 0x30, 0x40
		];
}
