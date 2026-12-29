using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Text;
using Dat.Types.Config;
using Dat.Types.Scores;
using NUnit.Framework;

namespace Tests;

[TestFixture]
public class GameCfgSerializationTests
{
	[Test]
	public void DefaultConfig_HasExpectedSizeAndDefaults()
	{
		var config = LocoConfig.CreateDefault();
		var bytes = config.ToBytes();
		var parsed = LocoConfig.Read(bytes);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(LocoConfig.StructLength));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(LocoConfig.FlagsOffset)), Is.EqualTo(0x00000008u));
			Assert.That(BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(LocoConfig.ResolutionWidthOffset)), Is.EqualTo(-1));
			Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(LocoConfig.BackupResolutionWidthOffset)), Is.EqualTo(0xFFFF));

			Assert.That(parsed.Flags, Is.EqualTo(GameCfgFlags.ExportObjectsWithSaves));
			Assert.That(parsed.ResolutionWidth, Is.EqualTo(-1));
			Assert.That(parsed.ResolutionHeight, Is.EqualTo(-1));
			Assert.That(parsed.BackupResolutionWidth, Is.EqualTo(0xFFFF));
			Assert.That(parsed.BackupResolutionHeight, Is.EqualTo(0xFFFF));
			Assert.That(parsed.Countdown, Is.EqualTo(0));
			Assert.That(parsed.Var0D, Is.False);
			Assert.That(parsed.AudioDeviceGuid, Is.EqualTo(new byte[LocoConfig.AudioDeviceGuidLength]));
			Assert.That(parsed.Var1E, Is.EqualTo(1));
			Assert.That(parsed.ForceSoftwareAudioMixer, Is.EqualTo(0u));
			Assert.That(parsed.MusicPlaying, Is.EqualTo(1));
			Assert.That(parsed.ConstructionMarker, Is.EqualTo(0));
			Assert.That(parsed.MaxVehicleSounds, Is.EqualTo(16));
			Assert.That(parsed.MaxSoundInstances, Is.EqualTo(10));
			Assert.That(parsed.SoundQuality, Is.EqualTo(2));
			Assert.That(parsed.MeasurementFormat, Is.EqualTo(MeasurementFormat.Imperial));
			Assert.That(parsed.Pad29, Is.EqualTo(1));
			Assert.That(parsed.KeyboardShortcuts, Has.Length.EqualTo(LocoConfig.KeyboardShortcutCount));
			Assert.That(parsed.KeyboardShortcuts, Is.All.EqualTo(new KeyboardShortcut(0xFF, 0xFF)));
			Assert.That(parsed.EdgeScrolling, Is.EqualTo(1));
			Assert.That(parsed.VehiclesMinScale, Is.EqualTo(2));
			Assert.That(parsed.Var72, Is.EqualTo(0));
			Assert.That(parsed.MusicPlaylist, Is.EqualTo(MusicPlaylistType.CurrentEra));
			Assert.That(parsed.HeightMarkerOffset, Is.EqualTo(0x100));
			Assert.That(
				parsed.NewsSettings,
				Is.EqualTo(new[]
				{
					NewsType.NewsWindow,
					NewsType.NewsWindow,
					NewsType.Ticker,
					NewsType.NewsWindow,
					NewsType.NewsWindow,
					NewsType.None,
				}));
			Assert.That(parsed.PreferredCurrency.Flags, Is.EqualTo(0x82u));
			Assert.That(parsed.PreferredCurrency.Name, Is.EqualTo("CURRDOLL"));
			Assert.That(parsed.PreferredCurrency.Checksum, Is.EqualTo(0u));
			Assert.That(parsed.EnabledMusic, Is.EqualTo(Enumerable.Repeat((byte)1, LocoConfig.EnabledMusicCount).ToArray()));
			Assert.That(parsed.PadA9, Is.EqualTo(Enumerable.Repeat((byte)1, LocoConfig.PadA9Length).ToArray()));
			Assert.That(parsed.Volume, Is.EqualTo(-1100));
			Assert.That(parsed.ConnectionTimeout, Is.EqualTo(25000u));
			Assert.That(parsed.LastHost, Is.EqualTo(string.Empty));
			Assert.That(parsed.StationNamesMinScale, Is.EqualTo(2));
			Assert.That(parsed.ScenarioSelectedTab, Is.EqualTo(0));
			Assert.That(parsed.PreferredName, Is.EqualTo(string.Empty));
		}
	}

	[Test]
	public void LocoConfig_ThrowsOnShortBuffer()
	{
		Assert.That(
			() => LocoConfig.Read(new byte[LocoConfig.StructLength - 1]),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("LocoConfig was 533 bytes, expected 534"));

		Assert.That(
			() => LocoConfig.CreateDefault().Write(new byte[LocoConfig.StructLength - 1]),
			Throws.TypeOf<ArgumentException>());
	}

	[Test]
	public void GameCfg_DefaultFileHasExpectedSizeAndMagic()
	{
		var bytes = GameCfgFile.CreateDefault().Write();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(bytes, Has.Length.EqualTo(GameCfgFile.StructLength));
			Assert.That(GameCfgFile.StructLength, Is.EqualTo(538));
			Assert.That(bytes[..4], Is.EqualTo(new byte[] { 0x72, 0x22, 0x06, 0x00 }));
			Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(bytes), Is.EqualTo(GameCfgFile.Magic));
		}
	}

	[Test]
	public void GameCfg_ThrowsOnInvalidHeaderAndTruncation()
	{
		Assert.That(
			() => GameCfgFile.Read(new byte[3]),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("game.cfg is 3 bytes, expected at least 4 for its magic number"));

		var wrongMagic = GameCfgFile.CreateDefault().Write();
		wrongMagic[0] = 1;
		wrongMagic[1] = 2;
		wrongMagic[2] = 3;
		wrongMagic[3] = 4;
		Assert.That(
			() => GameCfgFile.Read(wrongMagic),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("Not a legacy Locomotion game.cfg: magic number was 0x04030201, expected 0x00062272"));

		var truncated = GameCfgFile.CreateDefault().Write()[..(GameCfgFile.StructLength - 1)];
		Assert.That(
			() => GameCfgFile.Read(truncated),
			Throws.TypeOf<InvalidDataException>().With.Message.EqualTo("game.cfg is truncated: expected at least 538 bytes, found 537"));
	}

	[Test]
	public void GameCfg_RoundTripsConfigurationAndTrailingData()
	{
		var body = Enumerable.Range(0, LocoConfig.StructLength).Select(i => (byte)(i & 0xFF)).ToArray();
		body[LocoConfig.Var0DOffset] = 1;
		var trailing = new byte[] { 0xAA, 0xBB, 0xCC };
		var raw = new List<byte>();
		raw.AddRange(new byte[] { 0x72, 0x22, 0x06, 0x00 });
		raw.AddRange(body);
		raw.AddRange(trailing);

		var parsed = GameCfgFile.Read(raw.ToArray());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Config.Var0D, Is.True);
			Assert.That(parsed.TrailingData, Is.EqualTo(trailing));
			Assert.That(parsed.Write(), Is.EqualTo(raw.ToArray()));
		}

		var defaultFile = GameCfgFile.CreateDefault();
		defaultFile.TrailingData = [0x01, 0x02];
		var reparsed = GameCfgFile.Read(defaultFile.Write());
		using (Assert.EnterMultipleScope())
		{
			Assert.That(reparsed.TrailingData, Is.EqualTo(new byte[] { 0x01, 0x02 }));
			Assert.That(reparsed.Write(), Is.EqualTo(defaultFile.Write()));
		}
	}

	[Test]
	public void LocoConfig_RoundTripsEveryField()
	{
		var shortcuts = Enumerable.Range(0, LocoConfig.KeyboardShortcutCount)
			.Select(i => new KeyboardShortcut((byte)i, (byte)(i + 1)))
			.ToArray();
		var enabledMusic = Enumerable.Range(0, LocoConfig.EnabledMusicCount)
			.Select(i => (byte)(i % 2))
			.ToArray();
		var padA9 = Enumerable.Range(0, LocoConfig.PadA9Length)
			.Select(i => (byte)i)
			.ToArray();
		var guid = Enumerable.Range(1, LocoConfig.AudioDeviceGuidLength)
			.Select(i => (byte)i)
			.ToArray();
		var news = new[]
		{
			NewsType.Ticker,
			NewsType.None,
			NewsType.NewsWindow,
			NewsType.Ticker,
			NewsType.None,
			NewsType.NewsWindow,
		};

		var config = new LocoConfig
		{
			Flags = GameCfgFlags.GridlinesOnLandscape | GameCfgFlags.LandscapeSmoothing | GameCfgFlags.UsePreferredOwnerName,
			ResolutionWidth = 800,
			ResolutionHeight = 600,
			BackupResolutionWidth = 1024,
			BackupResolutionHeight = 768,
			Countdown = 5,
			Var0D = true,
			AudioDeviceGuid = guid,
			Var1E = 2,
			ForceSoftwareAudioMixer = 1,
			MusicPlaying = 0,
			ConstructionMarker = 1,
			MaxVehicleSounds = 20,
			MaxSoundInstances = 12,
			SoundQuality = 3,
			MeasurementFormat = MeasurementFormat.Metric,
			Pad29 = 2,
			KeyboardShortcuts = shortcuts,
			EdgeScrolling = 0,
			VehiclesMinScale = 3,
			Var72 = 1,
			MusicPlaylist = MusicPlaylistType.Custom,
			HeightMarkerOffset = 0x200,
			NewsSettings = news,
			PreferredCurrency = new OpenLocoObjectHeader { Flags = 0x81, Name = "DOLLAR", Checksum = 0xAABBCCDD },
			EnabledMusic = enabledMusic,
			PadA9 = padA9,
			Volume = -500,
			ConnectionTimeout = 1000,
			LastHost = "host.example",
			StationNamesMinScale = 1,
			ScenarioSelectedTab = 2,
			PreferredName = "Player One",
		};

		var parsed = LocoConfig.Read(config.ToBytes());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.Flags, Is.EqualTo(config.Flags));
			Assert.That(parsed.ResolutionWidth, Is.EqualTo(800));
			Assert.That(parsed.ResolutionHeight, Is.EqualTo(600));
			Assert.That(parsed.BackupResolutionWidth, Is.EqualTo(1024));
			Assert.That(parsed.BackupResolutionHeight, Is.EqualTo(768));
			Assert.That(parsed.Countdown, Is.EqualTo(5));
			Assert.That(parsed.Var0D, Is.True);
			Assert.That(parsed.AudioDeviceGuid, Is.EqualTo(guid));
			Assert.That(parsed.Var1E, Is.EqualTo(2));
			Assert.That(parsed.ForceSoftwareAudioMixer, Is.EqualTo(1u));
			Assert.That(parsed.MusicPlaying, Is.EqualTo(0));
			Assert.That(parsed.ConstructionMarker, Is.EqualTo(1));
			Assert.That(parsed.MaxVehicleSounds, Is.EqualTo(20));
			Assert.That(parsed.MaxSoundInstances, Is.EqualTo(12));
			Assert.That(parsed.SoundQuality, Is.EqualTo(3));
			Assert.That(parsed.MeasurementFormat, Is.EqualTo(MeasurementFormat.Metric));
			Assert.That(parsed.Pad29, Is.EqualTo(2));
			Assert.That(parsed.KeyboardShortcuts, Is.EqualTo(shortcuts));
			Assert.That(parsed.EdgeScrolling, Is.EqualTo(0));
			Assert.That(parsed.VehiclesMinScale, Is.EqualTo(3));
			Assert.That(parsed.Var72, Is.EqualTo(1));
			Assert.That(parsed.MusicPlaylist, Is.EqualTo(MusicPlaylistType.Custom));
			Assert.That(parsed.HeightMarkerOffset, Is.EqualTo(0x200));
			Assert.That(parsed.NewsSettings, Is.EqualTo(news));
			Assert.That(parsed.PreferredCurrency.Flags, Is.EqualTo(0x81u));
			Assert.That(parsed.PreferredCurrency.Name, Is.EqualTo("DOLLAR"));
			Assert.That(parsed.PreferredCurrency.Checksum, Is.EqualTo(0xAABBCCDDu));
			Assert.That(parsed.EnabledMusic, Is.EqualTo(enabledMusic));
			Assert.That(parsed.PadA9, Is.EqualTo(padA9));
			Assert.That(parsed.Volume, Is.EqualTo(-500));
			Assert.That(parsed.ConnectionTimeout, Is.EqualTo(1000u));
			Assert.That(parsed.LastHost, Is.EqualTo("host.example"));
			Assert.That(parsed.StationNamesMinScale, Is.EqualTo(1));
			Assert.That(parsed.ScenarioSelectedTab, Is.EqualTo(2));
			Assert.That(parsed.PreferredName, Is.EqualTo("Player One"));
		}
	}

	[Test]
	public void StringFields_AreNulTerminatedTruncatedAndCleared()
	{
		var config = new LocoConfig
		{
			LastHost = new string('H', 70),
			PreferredName = new string('P', 300),
		};

		using (Assert.EnterMultipleScope())
		{
			Assert.That(config.LastHost, Has.Length.EqualTo(LocoConfig.LastHostLength - 1));
			Assert.That(config.PreferredName, Has.Length.EqualTo(LocoConfig.PreferredNameLength - 1));
		}

		var bytes = config.ToBytes();
		Assert.That(bytes.AsSpan(LocoConfig.LastHostOffset, LocoConfig.LastHostLength).IndexOf((byte)0), Is.GreaterThanOrEqualTo(63));

		config.LastHost = "short";
		config.PreferredName = "name";
		var parsed = LocoConfig.Read(config.ToBytes());
		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.LastHost, Is.EqualTo("short"));
			Assert.That(parsed.PreferredName, Is.EqualTo("name"));
			Assert.That(parsed.LastHostBytes.Length, Is.EqualTo(LocoConfig.LastHostLength));
			Assert.That(parsed.LastHostBytes.Skip(5), Is.All.EqualTo((byte)0));
		}

		config.LastHostBytes = [0xE9, (byte)'A', 0];
		config.PreferredName = string.Empty;
		var latin1 = LocoConfig.Read(config.ToBytes());
		using (Assert.EnterMultipleScope())
		{
			Assert.That(latin1.LastHost, Is.EqualTo("\u00E9A"));
			Assert.That(latin1.PreferredName, Is.EqualTo(string.Empty));
		}
	}

	[Test]
	public void FixedArrays_PadAndTruncateOnWrite()
	{
		var config = new LocoConfig
		{
			AudioDeviceGuid = [1, 2],
			EnabledMusic = Enumerable.Repeat((byte)1, 40).ToArray(),
			PadA9 = Enumerable.Repeat((byte)2, 10).ToArray(),
			KeyboardShortcuts = [new KeyboardShortcut(1, 2), new KeyboardShortcut(3, 4)],
			NewsSettings = [NewsType.Ticker, NewsType.NewsWindow],
		};

		using (Assert.EnterMultipleScope())
		{
			Assert.That(config.AudioDeviceGuid, Has.Length.EqualTo(LocoConfig.AudioDeviceGuidLength));
			Assert.That(config.AudioDeviceGuid[0], Is.EqualTo(1));
			Assert.That(config.AudioDeviceGuid[1], Is.EqualTo(2));
			Assert.That(config.AudioDeviceGuid.Skip(2), Is.All.EqualTo((byte)0));
			Assert.That(config.EnabledMusic, Has.Length.EqualTo(LocoConfig.EnabledMusicCount));
			Assert.That(config.PadA9, Has.Length.EqualTo(LocoConfig.PadA9Length));
		}

		var parsed = LocoConfig.Read(config.ToBytes());
		using (Assert.EnterMultipleScope())
		{
			Assert.That(parsed.KeyboardShortcuts, Has.Length.EqualTo(LocoConfig.KeyboardShortcutCount));
			Assert.That(parsed.KeyboardShortcuts[0], Is.EqualTo(new KeyboardShortcut(1, 2)));
			Assert.That(parsed.KeyboardShortcuts[1], Is.EqualTo(new KeyboardShortcut(3, 4)));
			Assert.That(parsed.KeyboardShortcuts.Skip(2), Is.All.EqualTo(new KeyboardShortcut(0xFF, 0xFF)));
			Assert.That(parsed.NewsSettings, Has.Length.EqualTo(LocoConfig.NewsSettingsCount));
			Assert.That(parsed.NewsSettings[0], Is.EqualTo(NewsType.Ticker));
			Assert.That(parsed.NewsSettings[1], Is.EqualTo(NewsType.NewsWindow));
			Assert.That(parsed.NewsSettings.Skip(2), Is.All.EqualTo(NewsType.None));
			Assert.That(parsed.EnabledMusic, Is.EqualTo(Enumerable.Repeat((byte)1, LocoConfig.EnabledMusicCount).ToArray()));
			var expectedPadA9 = new byte[LocoConfig.PadA9Length];
			Array.Fill(expectedPadA9, (byte)2, 0, 10);
			Assert.That(parsed.PadA9, Is.EqualTo(expectedPadA9));
		}
	}

	[Test]
	public void ReadFile_And_WriteFile_RoundTrip()
	{
		var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.cfg");
		try
		{
			var file = GameCfgFile.CreateDefault();
			file.Config.PreferredName = "Round Trip";
			file.Config.LastHost = "127.0.0.1";
			file.TrailingData = [0x10, 0x20];
			file.WriteFile(path);

			var parsed = GameCfgFile.ReadFile(path);

			using (Assert.EnterMultipleScope())
			{
				Assert.That(parsed.Config.PreferredName, Is.EqualTo("Round Trip"));
				Assert.That(parsed.Config.LastHost, Is.EqualTo("127.0.0.1"));
				Assert.That(parsed.TrailingData, Is.EqualTo(new byte[] { 0x10, 0x20 }));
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
	public void ParsesRealLegacyGameCfgSample()
	{
		const string path = @"Q:\Games\Locomotion\LocomotionAssets\Data\GAME.CFG";
		if (!File.Exists(path))
		{
			Assert.Ignore("Real GAME.CFG sample not available");
		}

		var raw = File.ReadAllBytes(path);
		var file = GameCfgFile.Read(raw);
		var config = file.Config;

		using (Assert.EnterMultipleScope())
		{
			Assert.That(raw, Has.Length.EqualTo(GameCfgFile.StructLength));
			Assert.That(config.Flags, Is.EqualTo((GameCfgFlags)0x18));
			Assert.That(config.ResolutionWidth, Is.EqualTo(800));
			Assert.That(config.ResolutionHeight, Is.EqualTo(600));
			Assert.That(config.BackupResolutionWidth, Is.EqualTo(0xFFFF));
			Assert.That(config.BackupResolutionHeight, Is.EqualTo(0xFFFF));
			Assert.That(config.Countdown, Is.EqualTo(0xFF));
			Assert.That(config.Var0D, Is.True);
			Assert.That(config.Var1E, Is.EqualTo(1));
			Assert.That(config.MusicPlaying, Is.EqualTo(1));
			Assert.That(config.MaxVehicleSounds, Is.EqualTo(16));
			Assert.That(config.MaxSoundInstances, Is.EqualTo(10));
			Assert.That(config.SoundQuality, Is.EqualTo(2));
			Assert.That(config.MeasurementFormat, Is.EqualTo(MeasurementFormat.Imperial));
			Assert.That(config.Pad29, Is.EqualTo(1));
			Assert.That(config.KeyboardShortcuts, Has.Length.EqualTo(LocoConfig.KeyboardShortcutCount));
			Assert.That(config.KeyboardShortcuts[0], Is.EqualTo(new KeyboardShortcut(8, 0)));
			Assert.That(config.KeyboardShortcuts[1], Is.EqualTo(new KeyboardShortcut(8, 1)));
			Assert.That(config.KeyboardShortcuts[32], Is.EqualTo(new KeyboardShortcut(83, 2)));
			Assert.That(config.KeyboardShortcuts[34], Is.EqualTo(new KeyboardShortcut(112, 0)));
			Assert.That(config.EdgeScrolling, Is.EqualTo(1));
			Assert.That(config.VehiclesMinScale, Is.EqualTo(2));
			Assert.That(config.Var72, Is.EqualTo(1));
			Assert.That(config.MusicPlaylist, Is.EqualTo(MusicPlaylistType.CurrentEra));
			Assert.That(config.HeightMarkerOffset, Is.EqualTo(0x100));
			Assert.That(
				config.NewsSettings,
				Is.EqualTo(new[]
				{
					NewsType.NewsWindow,
					NewsType.NewsWindow,
					NewsType.NewsWindow,
					NewsType.Ticker,
					NewsType.NewsWindow,
					NewsType.NewsWindow,
				}));
			Assert.That(config.PreferredCurrency.Flags, Is.EqualTo(0x82u));
			Assert.That(config.PreferredCurrency.Name, Is.EqualTo("CURRDOLL"));
			Assert.That(config.PreferredCurrency.Checksum, Is.EqualTo(0u));
			Assert.That(config.EnabledMusic, Is.EqualTo(Enumerable.Repeat((byte)1, LocoConfig.EnabledMusicCount).ToArray()));
			Assert.That(config.PadA9, Is.EqualTo(Enumerable.Repeat((byte)1, LocoConfig.PadA9Length).ToArray()));
			Assert.That(config.Volume, Is.EqualTo(-1100));
			Assert.That(config.ConnectionTimeout, Is.EqualTo(25000u));
			Assert.That(config.LastHost, Is.EqualTo(string.Empty));
			Assert.That(config.StationNamesMinScale, Is.EqualTo(2));
			Assert.That(config.ScenarioSelectedTab, Is.EqualTo(0));
			Assert.That(config.PreferredName, Is.EqualTo(string.Empty));
			Assert.That(file.TrailingData, Is.Empty);
			Assert.That(file.Write(), Is.EqualTo(raw));
		}
	}
}