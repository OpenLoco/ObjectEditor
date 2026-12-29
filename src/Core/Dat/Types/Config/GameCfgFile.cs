using System.Buffers.Binary;
using System.IO;
using System.Text;
using Dat.Types.Scores;

namespace Dat.Types.Config;

[Flags]
public enum GameCfgFlags : uint
{
	None = 0,
	GridlinesOnLandscape = 1U << 0,
	ShowHeightAsUnits = 1U << 1,
	LandscapeSmoothing = 1U << 2,
	ExportObjectsWithSaves = 1U << 3,
	PreferredCurrencyForNewGames = 1U << 6,
	PreferredCurrencyAlways = 1U << 7,
	UsePreferredOwnerName = 1U << 9,
}

public enum MeasurementFormat : byte
{
	Imperial = 0,
	Metric = 1,
}

public enum NewsType : byte
{
	None = 0,
	Ticker = 1,
	NewsWindow = 2,
}

public enum MusicPlaylistType : byte
{
	CurrentEra = 0,
	All = 1,
	Custom = 2,
}

/// <summary>The legacy deprecated <c>LocoConfig::KeyboardShortcut</c> pair of raw key bytes.</summary>
public readonly record struct KeyboardShortcut(byte Var0, byte Var1);

/// <summary>
/// The packed 0x216-byte <c>LocoConfig</c> struct stored in Locomotion's legacy game.cfg
/// (compatible with OpenLoco's historical <c>Config::LocoConfig</c>). All fixed byte buffers and
/// unnamed padding fields are preserved as raw bytes so unchanged configs round-trip exactly.
/// </summary>
public sealed class LocoConfig
{
	public const int StructLength = 0x216;
	public const int KeyboardShortcutCount = 35;
	public const int KeyboardShortcutLength = 2;
	public const int NewsSettingsCount = 6;
	public const int EnabledMusicCount = 29;
	public const int AudioDeviceGuidLength = 16;
	public const int LastHostLength = 64;
	public const int PreferredNameLength = 256;
	public const int PadA9Length = 0xCC - 0xA9;

	public const int FlagsOffset = 0x00;
	public const int ResolutionWidthOffset = 0x04;
	public const int ResolutionHeightOffset = 0x06;
	public const int BackupResolutionWidthOffset = 0x08;
	public const int BackupResolutionHeightOffset = 0x0A;
	public const int CountdownOffset = 0x0C;
	public const int Var0DOffset = 0x0D;
	public const int AudioDeviceGuidOffset = 0x0E;
	public const int Var1EOffset = 0x1E;
	public const int ForceSoftwareAudioMixerOffset = 0x1F;
	public const int MusicPlayingOffset = 0x23;
	public const int ConstructionMarkerOffset = 0x24;
	public const int MaxVehicleSoundsOffset = 0x25;
	public const int MaxSoundInstancesOffset = 0x26;
	public const int SoundQualityOffset = 0x27;
	public const int MeasurementFormatOffset = 0x28;
	public const int Pad29Offset = 0x29;
	public const int KeyboardShortcutsOffset = 0x2A;
	public const int EdgeScrollingOffset = 0x70;
	public const int VehiclesMinScaleOffset = 0x71;
	public const int Var72Offset = 0x72;
	public const int MusicPlaylistOffset = 0x73;
	public const int HeightMarkerOffsetOffset = 0x74;
	public const int NewsSettingsOffset = 0x76;
	public const int PreferredCurrencyOffset = 0x7C;
	public const int EnabledMusicOffset = 0x8C;
	public const int PadA9Offset = 0xA9;
	public const int VolumeOffset = 0xCC;
	public const int ConnectionTimeoutOffset = 0xD0;
	public const int LastHostOffset = 0xD4;
	public const int StationNamesMinScaleOffset = 0x114;
	public const int ScenarioSelectedTabOffset = 0x115;
	public const int PreferredNameOffset = 0x116;

	byte[] audioDeviceGuid = new byte[AudioDeviceGuidLength];
	byte[] enabledMusic = new byte[EnabledMusicCount];
	byte[] padA9 = new byte[PadA9Length];
	byte[] lastHost = new byte[LastHostLength];
	byte[] preferredName = new byte[PreferredNameLength];

	public GameCfgFlags Flags { get; set; }
	public short ResolutionWidth { get; set; }
	public short ResolutionHeight { get; set; }
	public ushort BackupResolutionWidth { get; set; }
	public ushort BackupResolutionHeight { get; set; }
	public byte Countdown { get; set; }
	public bool Var0D { get; set; }

	public byte[] AudioDeviceGuid
	{
		get => audioDeviceGuid;
		set => audioDeviceGuid = CopyFixed(value, AudioDeviceGuidLength);
	}

	public byte Var1E { get; set; }
	public uint ForceSoftwareAudioMixer { get; set; }
	public byte MusicPlaying { get; set; }
	public byte ConstructionMarker { get; set; }
	public byte MaxVehicleSounds { get; set; }
	public byte MaxSoundInstances { get; set; }
	public byte SoundQuality { get; set; }
	public MeasurementFormat MeasurementFormat { get; set; }
	public byte Pad29 { get; set; }
	public KeyboardShortcut[] KeyboardShortcuts { get; set; } = new KeyboardShortcut[KeyboardShortcutCount];
	public byte EdgeScrolling { get; set; }
	public byte VehiclesMinScale { get; set; }
	public byte Var72 { get; set; }
	public MusicPlaylistType MusicPlaylist { get; set; }
	public ushort HeightMarkerOffset { get; set; }
	public NewsType[] NewsSettings { get; set; } = new NewsType[NewsSettingsCount];
	public OpenLocoObjectHeader PreferredCurrency { get; set; } = new();

	public byte[] EnabledMusic
	{
		get => enabledMusic;
		set => enabledMusic = CopyFixed(value, EnabledMusicCount);
	}

	public byte[] PadA9
	{
		get => padA9;
		set => padA9 = CopyFixed(value, PadA9Length);
	}

	public int Volume { get; set; }
	public uint ConnectionTimeout { get; set; }

	public byte[] LastHostBytes
	{
		get => lastHost;
		set => lastHost = CopyFixed(value, LastHostLength);
	}

	public string LastHost
	{
		get => ScoresStringCodec.Decode(lastHost);
		set => ScoresStringCodec.Encode(value, lastHost);
	}

	public byte StationNamesMinScale { get; set; }
	public byte ScenarioSelectedTab { get; set; }

	public byte[] PreferredNameBytes
	{
		get => preferredName;
		set => preferredName = CopyFixed(value, PreferredNameLength);
	}

	public string PreferredName
	{
		get => ScoresStringCodec.Decode(preferredName);
		set => ScoresStringCodec.Encode(value, preferredName);
	}

	/// <summary>OpenLoco's <c>kDefaultConfig</c>.</summary>
	public static LocoConfig CreateDefault()
	{
		var shortcuts = new KeyboardShortcut[KeyboardShortcutCount];
		Array.Fill(shortcuts, new KeyboardShortcut(0xFF, 0xFF));
		var enabledMusic = new byte[EnabledMusicCount];
		Array.Fill(enabledMusic, (byte)1);
		var padA9 = new byte[PadA9Length];
		Array.Fill(padA9, (byte)1);

		return new LocoConfig
		{
			Flags = GameCfgFlags.ExportObjectsWithSaves,
			ResolutionWidth = -1,
			ResolutionHeight = -1,
			BackupResolutionWidth = 0xFFFF,
			BackupResolutionHeight = 0xFFFF,
			Countdown = 0,
			Var0D = false,
			Var1E = 1,
			ForceSoftwareAudioMixer = 0,
			MusicPlaying = 1,
			ConstructionMarker = 0,
			MaxVehicleSounds = 16,
			MaxSoundInstances = 10,
			SoundQuality = 2,
			MeasurementFormat = MeasurementFormat.Imperial,
			Pad29 = 1,
			KeyboardShortcuts = shortcuts,
			EdgeScrolling = 1,
			VehiclesMinScale = 2,
			Var72 = 0,
			MusicPlaylist = MusicPlaylistType.CurrentEra,
			HeightMarkerOffset = 0x100,
			NewsSettings =
			[
				NewsType.NewsWindow,
				NewsType.NewsWindow,
				NewsType.Ticker,
				NewsType.NewsWindow,
				NewsType.NewsWindow,
				NewsType.None,
			],
			PreferredCurrency = new OpenLocoObjectHeader
			{
				Flags = 0x82,
				// OpenLoco's kDefaultPreferredCurrency stores all 8 bytes without a NUL terminator.
				NameBytes = Encoding.ASCII.GetBytes("CURRDOLL"),
				Checksum = 0,
			},
			EnabledMusic = enabledMusic,
			PadA9 = padA9,
			Volume = -1100,
			ConnectionTimeout = 25000,
			StationNamesMinScale = 2,
			ScenarioSelectedTab = 0,
		};
	}

	public static LocoConfig Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < StructLength)
		{
			throw new InvalidDataException($"LocoConfig was {data.Length} bytes, expected {StructLength}");
		}

		var shortcuts = new KeyboardShortcut[KeyboardShortcutCount];
		for (var i = 0; i < KeyboardShortcutCount; i++)
		{
			var offset = KeyboardShortcutsOffset + (i * KeyboardShortcutLength);
			shortcuts[i] = new KeyboardShortcut(data[offset], data[offset + 1]);
		}

		var news = new NewsType[NewsSettingsCount];
		for (var i = 0; i < NewsSettingsCount; i++)
		{
			news[i] = (NewsType)data[NewsSettingsOffset + i];
		}

		return new LocoConfig
		{
			Flags = (GameCfgFlags)BinaryPrimitives.ReadUInt32LittleEndian(data[FlagsOffset..]),
			ResolutionWidth = BinaryPrimitives.ReadInt16LittleEndian(data[ResolutionWidthOffset..]),
			ResolutionHeight = BinaryPrimitives.ReadInt16LittleEndian(data[ResolutionHeightOffset..]),
			BackupResolutionWidth = BinaryPrimitives.ReadUInt16LittleEndian(data[BackupResolutionWidthOffset..]),
			BackupResolutionHeight = BinaryPrimitives.ReadUInt16LittleEndian(data[BackupResolutionHeightOffset..]),
			Countdown = data[CountdownOffset],
			Var0D = data[Var0DOffset] != 0,
			AudioDeviceGuid = data.Slice(AudioDeviceGuidOffset, AudioDeviceGuidLength).ToArray(),
			Var1E = data[Var1EOffset],
			ForceSoftwareAudioMixer = BinaryPrimitives.ReadUInt32LittleEndian(data[ForceSoftwareAudioMixerOffset..]),
			MusicPlaying = data[MusicPlayingOffset],
			ConstructionMarker = data[ConstructionMarkerOffset],
			MaxVehicleSounds = data[MaxVehicleSoundsOffset],
			MaxSoundInstances = data[MaxSoundInstancesOffset],
			SoundQuality = data[SoundQualityOffset],
			MeasurementFormat = (MeasurementFormat)data[MeasurementFormatOffset],
			Pad29 = data[Pad29Offset],
			KeyboardShortcuts = shortcuts,
			EdgeScrolling = data[EdgeScrollingOffset],
			VehiclesMinScale = data[VehiclesMinScaleOffset],
			Var72 = data[Var72Offset],
			MusicPlaylist = (MusicPlaylistType)data[MusicPlaylistOffset],
			HeightMarkerOffset = BinaryPrimitives.ReadUInt16LittleEndian(data[HeightMarkerOffsetOffset..]),
			NewsSettings = news,
			PreferredCurrency = OpenLocoObjectHeader.Read(data.Slice(PreferredCurrencyOffset, OpenLocoObjectHeader.StructLength)),
			EnabledMusic = data.Slice(EnabledMusicOffset, EnabledMusicCount).ToArray(),
			PadA9 = data.Slice(PadA9Offset, PadA9Length).ToArray(),
			Volume = BinaryPrimitives.ReadInt32LittleEndian(data[VolumeOffset..]),
			ConnectionTimeout = BinaryPrimitives.ReadUInt32LittleEndian(data[ConnectionTimeoutOffset..]),
			LastHostBytes = data.Slice(LastHostOffset, LastHostLength).ToArray(),
			StationNamesMinScale = data[StationNamesMinScaleOffset],
			ScenarioSelectedTab = data[ScenarioSelectedTabOffset],
			PreferredNameBytes = data.Slice(PreferredNameOffset, PreferredNameLength).ToArray(),
		};
	}

	public void Write(Span<byte> destination)
	{
		if (destination.Length < StructLength)
		{
			throw new ArgumentException($"Destination must be at least {StructLength} bytes", nameof(destination));
		}

		destination[..StructLength].Clear();
		BinaryPrimitives.WriteUInt32LittleEndian(destination[FlagsOffset..], (uint)Flags);
		BinaryPrimitives.WriteInt16LittleEndian(destination[ResolutionWidthOffset..], ResolutionWidth);
		BinaryPrimitives.WriteInt16LittleEndian(destination[ResolutionHeightOffset..], ResolutionHeight);
		BinaryPrimitives.WriteUInt16LittleEndian(destination[BackupResolutionWidthOffset..], BackupResolutionWidth);
		BinaryPrimitives.WriteUInt16LittleEndian(destination[BackupResolutionHeightOffset..], BackupResolutionHeight);
		destination[CountdownOffset] = Countdown;
		destination[Var0DOffset] = (byte)(Var0D ? 1 : 0);
		audioDeviceGuid.AsSpan(0, AudioDeviceGuidLength).CopyTo(destination[AudioDeviceGuidOffset..]);
		destination[Var1EOffset] = Var1E;
		BinaryPrimitives.WriteUInt32LittleEndian(destination[ForceSoftwareAudioMixerOffset..], ForceSoftwareAudioMixer);
		destination[MusicPlayingOffset] = MusicPlaying;
		destination[ConstructionMarkerOffset] = ConstructionMarker;
		destination[MaxVehicleSoundsOffset] = MaxVehicleSounds;
		destination[MaxSoundInstancesOffset] = MaxSoundInstances;
		destination[SoundQualityOffset] = SoundQuality;
		destination[MeasurementFormatOffset] = (byte)MeasurementFormat;
		destination[Pad29Offset] = Pad29;

		for (var i = 0; i < KeyboardShortcutCount; i++)
		{
			var shortcut = i < KeyboardShortcuts.Length ? KeyboardShortcuts[i] : new KeyboardShortcut(0xFF, 0xFF);
			var offset = KeyboardShortcutsOffset + (i * KeyboardShortcutLength);
			destination[offset] = shortcut.Var0;
			destination[offset + 1] = shortcut.Var1;
		}

		destination[EdgeScrollingOffset] = EdgeScrolling;
		destination[VehiclesMinScaleOffset] = VehiclesMinScale;
		destination[Var72Offset] = Var72;
		destination[MusicPlaylistOffset] = (byte)MusicPlaylist;
		BinaryPrimitives.WriteUInt16LittleEndian(destination[HeightMarkerOffsetOffset..], HeightMarkerOffset);

		for (var i = 0; i < NewsSettingsCount; i++)
		{
			destination[NewsSettingsOffset + i] = i < NewsSettings.Length ? (byte)NewsSettings[i] : (byte)NewsType.None;
		}

		PreferredCurrency.Write(destination.Slice(PreferredCurrencyOffset, OpenLocoObjectHeader.StructLength));
		enabledMusic.AsSpan(0, EnabledMusicCount).CopyTo(destination[EnabledMusicOffset..]);
		padA9.AsSpan(0, PadA9Length).CopyTo(destination[PadA9Offset..]);
		BinaryPrimitives.WriteInt32LittleEndian(destination[VolumeOffset..], Volume);
		BinaryPrimitives.WriteUInt32LittleEndian(destination[ConnectionTimeoutOffset..], ConnectionTimeout);
		lastHost.AsSpan(0, LastHostLength).CopyTo(destination[LastHostOffset..]);
		destination[StationNamesMinScaleOffset] = StationNamesMinScale;
		destination[ScenarioSelectedTabOffset] = ScenarioSelectedTab;
		preferredName.AsSpan(0, PreferredNameLength).CopyTo(destination[PreferredNameOffset..]);
	}

	public byte[] ToBytes()
	{
		var bytes = new byte[StructLength];
		Write(bytes);
		return bytes;
	}

	static byte[] CopyFixed(byte[]? source, int length)
	{
		var result = new byte[length];
		if (source != null)
		{
			source.AsSpan(0, Math.Min(source.Length, length)).CopyTo(result);
		}

		return result;
	}
}

/// <summary>
/// A parsed legacy Locomotion game.cfg: the 0x00062272 magic number followed by a packed
/// 0x216-byte LocoConfig, matching OpenLoco's historical <c>readLegacy</c>/<c>writeLegacyConfig</c>
/// (total 0x21A bytes). Extra bytes are preserved as TrailingData.
/// </summary>
public sealed class GameCfgFile
{
	public const uint Magic = 0x00062272;
	public const int HeaderLength = sizeof(uint);
	public const int StructLength = HeaderLength + LocoConfig.StructLength;

	public LocoConfig Config { get; set; } = LocoConfig.CreateDefault();
	public byte[] TrailingData { get; set; } = [];

	public static GameCfgFile CreateDefault()
		=> new();

	public static GameCfgFile Read(ReadOnlySpan<byte> data)
	{
		if (data.Length < HeaderLength)
		{
			throw new InvalidDataException($"game.cfg is {data.Length} bytes, expected at least {HeaderLength} for its magic number");
		}

		var magic = BinaryPrimitives.ReadUInt32LittleEndian(data);
		if (magic != Magic)
		{
			throw new InvalidDataException($"Not a legacy Locomotion game.cfg: magic number was 0x{magic:X8}, expected 0x{Magic:X8}");
		}

		if (data.Length < StructLength)
		{
			throw new InvalidDataException($"game.cfg is truncated: expected at least {StructLength} bytes, found {data.Length}");
		}

		return new GameCfgFile
		{
			Config = LocoConfig.Read(data[HeaderLength..StructLength]),
			TrailingData = data[StructLength..].ToArray(),
		};
	}

	public static GameCfgFile ReadFile(string path)
		=> Read(File.ReadAllBytes(path));

	public byte[] Write()
	{
		var bytes = new byte[StructLength + TrailingData.Length];
		BinaryPrimitives.WriteUInt32LittleEndian(bytes, Magic);
		Config.Write(bytes.AsSpan(HeaderLength, LocoConfig.StructLength));
		TrailingData.CopyTo(bytes, StructLength);
		return bytes;
	}

	public void WriteFile(string path)
		=> File.WriteAllBytes(path, Write());
}