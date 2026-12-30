// DAT/S5 binary parsing — nullable analysis cannot reason about offset-based field population.
#pragma warning disable CS8618, CS8602, CS8604, CS8601, CS8625, CS8629

using Dat.Data;
using Dat.FileParsing;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Graphics;
using Definitions.ObjectModels.Objects.TrackSignal;
using Definitions.ObjectModels.Types;
using static Dat.Loaders.TrackSignalObjectLoader;

namespace Dat.Loaders;

public abstract class TrackSignalObjectLoader : IDatObjectLoader
{
	public static class Constants
	{
		public const int ModsLength = 7;
	}

	internal static class StructSizes
	{
		public const int Dat = 0x1E;
	}

	public static ObjectType ObjectType => ObjectType.TrackSignal;
	public static DatObjectType DatObjectType => DatObjectType.TrackSignal;

	public static LocoObject Load(Stream stream)
	{
		var initialStreamPosition = stream.Position;

		using (var br = new LocoBinaryReader(stream))
		{
			var model = new TrackSignalObject();

			// fixed
			br.SkipStringId(); // Name offset, not part of object definition
			model.Flags = ((DatTrackSignalObjectFlags)br.ReadUInt16()).Convert();
			model.AnimationSpeed = br.ReadByte();
			model.NumFrames = br.ReadByte();
			model.BuildCostFactor = br.ReadInt16();
			model.SellCostFactor = br.ReadInt16();
			model.CostIndex = br.ReadByte();
			br.SkipByte(); // pad_0B, not part of object definition
			br.SkipStringId(); // Description, not part of object definition
			br.SkipImageId(); // BaseImageOffset, not part of object definition
			var compatibleTrackCount = br.ReadByte();
			br.SkipObjectId(Constants.ModsLength); // Mods, not part of object definition
			model.DesignedYear = br.ReadUInt16();
			model.ObsoleteYear = br.ReadUInt16();

			// sanity check
			ArgumentOutOfRangeException.ThrowIfNotEqual(stream.Position, initialStreamPosition + ObjectAttributes.StructSize(DatObjectType), nameof(stream.Position));

			// string table
			var stringTable = SawyerStreamReader.ReadStringTableStream(stream, ObjectAttributes.StringTable(DatObjectType), null);

			// variable
			model.CompatibleTrackObjects = [.. br.ReadS5HeaderList(compatibleTrackCount)];

			// image table
			var imageList = SawyerStreamReader.ReadImageTable(br).Table;

			// define groups
			var imageTable = ImageTableGrouper.CreateImageTable(model, ObjectType, imageList);

			return new LocoObject(ObjectType, model, stringTable, imageTable);
		}
	}

	public static void Save(Stream stream, LocoObject obj)
	{
		var initialStreamPosition = stream.Position;
		var model = obj.Object as TrackSignalObject;

		using (var bw = new LocoBinaryWriter(stream))
		{
			bw.WriteEmptyStringId();// Name offset, not part of object definition
			bw.Write((uint16_t)model.Flags);
			bw.Write(model.AnimationSpeed);
			bw.Write(model.NumFrames);
			bw.Write(model.BuildCostFactor);
			bw.Write(model.SellCostFactor);
			bw.Write(model.CostIndex);
			bw.WriteEmptyBytes(1); // pad_0B, not part of object definition
			bw.Write((string_id)0); // Description, not part of object definition
			bw.Write((image_id)0); // BaseImageOffset, not part of object definition
			bw.Write((uint8_t)model.CompatibleTrackObjects.Count);
			bw.WriteEmptyObjectId(Constants.ModsLength); // Mods, not part of object definition
			bw.Write(model.DesignedYear);
			bw.Write(model.ObsoleteYear);

			// sanity check
			ArgumentOutOfRangeException.ThrowIfNotEqual(stream.Position, initialStreamPosition + ObjectAttributes.StructSize(DatObjectType), nameof(stream.Position));

			// string table
			SawyerStreamWriter.WriteStringTable(stream, obj.StringTable);

			// variable
			bw.WriteS5HeaderList(model.CompatibleTrackObjects);

			// image table
			SawyerStreamWriter.WriteImageTable(stream, obj.ImageTable.GraphicsElements);
		}
	}

	[Flags]
	internal enum DatTrackSignalObjectFlags : uint16_t
	{
		None = 0 << 0,
		IsLeft = 1 << 0,
		HasLights = 1 << 1,
		unk_02 = 1 << 2, // OpenLoco: unk2
	}

}

static class TrackSignalFlagsConverter
{
	public static DatTrackSignalObjectFlags Convert(this TrackSignalObjectFlags trackSignalFlags)
		=> (DatTrackSignalObjectFlags)trackSignalFlags;

	public static TrackSignalObjectFlags Convert(this DatTrackSignalObjectFlags datTrackSignalFlags)
		=> (TrackSignalObjectFlags)datTrackSignalFlags;
}
