// DAT/S5 binary parsing — nullable analysis cannot reason about offset-based field population.
#pragma warning disable CS8618, CS8602, CS8604, CS8601, CS8625, CS8629

using Dat.Data;
using Dat.FileParsing;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Objects.Sound;
using Definitions.ObjectModels.Types;

namespace Dat.Loaders;

public abstract class SoundObjectLoader : IDatObjectLoader
{
	public static class Constants
	{
		// OpenLoco: unknown structure size 0x10 per entry; vanilla objects have one zero-filled entry.
		public const int UnknownStructCount = 1;
		public const int UnknownStructSize = 16;
		public const int SoundDataVersion = 1;
		public const int LoopStartOffset = 8;
	}

	public static class StructSizes
	{
		public const int Dat = 0x0C;
		public const int SoundDataHeader = 0x1E;
	}

	public static ObjectType ObjectType => ObjectType.Sound;
	public static DatObjectType DatObjectType => DatObjectType.Sound;

	public static LocoObject Load(Stream stream)
	{
		var initialStreamPosition = stream.Position;

		using (var br = new LocoBinaryReader(stream))
		{
			var model = new SoundObject();

			// fixed
			br.SkipStringId(); // Name offset, not part of object definition
			br.SkipPointer(); // SoundObjectDataPtr, not part of object definition
			model.Loop = br.ReadByte() != 0;
			br.SkipByte(); // 0x07 is a padding byte
			model.Volume = br.ReadUInt32();

			// sanity check
			ArgumentOutOfRangeException.ThrowIfNotEqual(stream.Position, initialStreamPosition + ObjectAttributes.StructSize(DatObjectType), nameof(stream.Position));

			// string table
			var stringTable = SawyerStreamReader.ReadStringTableStream(stream, ObjectAttributes.StringTable(DatObjectType), null);

			// variable
			LoadVariable(br, model);

			// image table
			// N/A

			return new LocoObject(ObjectType, model, stringTable);
		}
	}

	private static void LoadVariable(LocoBinaryReader br, SoundObject model)
	{
		var unknownStructCount = br.ReadUInt32();
		_ = br.ReadUInt32(); // total sound data length, derived when saving
		_ = br.ReadBytes((int)unknownStructCount * Constants.UnknownStructSize);
		_ = br.ReadInt32(); // sound data version
		_ = br.ReadInt32(); // loop start offset
		_ = br.ReadUInt32(); // sample data length, derived from PcmData when saving

		model.Format = br.ReadSoundEffect();
		model.PcmData = br.ReadToEnd();
	}

	public static void Save(Stream stream, LocoObject obj)
	{
		var initialStreamPosition = stream.Position;
		var model = (SoundObject)obj.Object;

		using (var bw = new LocoBinaryWriter(stream))
		{
			bw.WriteEmptyStringId(); // Name offset, not part of object definition
			bw.WriteEmptyPointer();
			bw.Write(model.Loop ? (uint8_t)1 : (uint8_t)0);
			bw.WriteEmptyBytes(1); // 0x07 is a padding byte
			bw.Write(model.Volume);

			// sanity check
			ArgumentOutOfRangeException.ThrowIfNotEqual(stream.Position, initialStreamPosition + ObjectAttributes.StructSize(DatObjectType), nameof(stream.Position));

			// string table
			SawyerStreamWriter.WriteStringTable(stream, obj.StringTable);

			// variable
			SaveVariable(model, bw);

			// image table
			// N/A
		}
	}

	private static void SaveVariable(SoundObject model, LocoBinaryWriter bw)
	{
		bw.Write((uint32_t)Constants.UnknownStructCount);
		bw.Write((uint32_t)(StructSizes.SoundDataHeader + model.PcmData.Length));
		bw.WriteEmptyBytes(Constants.UnknownStructCount * Constants.UnknownStructSize);
		bw.Write(Constants.SoundDataVersion);
		bw.Write(Constants.LoopStartOffset);
		bw.Write((uint32_t)model.PcmData.Length);
		bw.Write(model.Format);
		bw.Write(model.PcmData);
	}
}
