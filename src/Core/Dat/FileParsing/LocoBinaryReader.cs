using Dat.Converters;
using Dat.Types;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Objects.Shared;
using Definitions.ObjectModels.Objects.Sound;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using System.Text;

namespace Dat.FileParsing;

public class LocoBinaryReader : BinaryReader
{
	public LocoBinaryReader(Stream input) : base(input, Encoding.UTF8, leaveOpen: true)
	{ }

	// suppress CS0809: these overrides are intentionally marked [Obsolete] to surface incorrect usage
	// at compile time. The base members are non-obsolete, which is exactly the point of this override.
#pragma warning disable CS0809
	[Obsolete("This method does not correctly read bytes from the stream. Use PeekByte instead.")]
	public override int PeekChar()
		=> throw new NotImplementedException("This method does not correctly read bytes from the stream. Use PeekByte instead.");

	[Obsolete("Use as specific Read method for the data type you want to read.")]
	public override int Read()
		=> throw new NotImplementedException("Use as specific Read method for the data type you want to read.");
#pragma warning restore CS0809

	public void SkipTerminator()
		=> SkipBytes(1);

	public void SkipByte()
		=> SkipBytes(1);

	public void SkipBytes(int count)
		=> _ = BaseStream.Seek(count, SeekOrigin.Current);

	public void SkipUInt16(int count = 1)
		=> _ = BaseStream.Seek(2 * count, SeekOrigin.Current);

	public void SkipInt16(int count = 1)
		=> _ = BaseStream.Seek(2 * count, SeekOrigin.Current);

	public void SkipUInt32(int count = 1)
		=> _ = BaseStream.Seek(4 * count, SeekOrigin.Current);

	public void SkipInt32(int count = 1)
		=> _ = BaseStream.Seek(4 * count, SeekOrigin.Current);

	public void SkipStringId(int count = 1)
		=> _ = BaseStream.Seek(2 * count, SeekOrigin.Current);

	public void SkipObjectId(int count = 1)
		=> _ = BaseStream.Seek(1 * count, SeekOrigin.Current);

	public void SkipImageId(int count = 1)
		=> _ = BaseStream.Seek(4 * count, SeekOrigin.Current);

	public void SkipPointer(int count = 1)
		=> _ = BaseStream.Seek(4 * count, SeekOrigin.Current);

	public byte PeekByte(int ahead = 0)
	{
		var currentPosition = BaseStream.Position;
		_ = BaseStream.Seek(ahead, SeekOrigin.Current);
		var value = ReadByte();
		_ = BaseStream.Seek(currentPosition, SeekOrigin.Begin);
		return value;
	}

	public uint16_t PeekUInt16(int ahead = 0)
	{
		var currentPosition = BaseStream.Position;
		_ = BaseStream.Seek(ahead, SeekOrigin.Current);
		var value = ReadUInt16();
		_ = BaseStream.Seek(currentPosition, SeekOrigin.Begin);
		return value;
	}

	public byte[] ReadToEnd()
	{
		var currentPosition = BaseStream.Position;
		var length = (int)(BaseStream.Length - currentPosition);
		var buffer = new byte[length];
		_ = Read(buffer, 0, length);
		return buffer;
	}

	public static IEnumerable<ObjectModelHeader> ReadS5HeaderList(Stream stream, int count)
	{
		using var br = new LocoBinaryReader(stream);
		return br.ReadS5HeaderList(count);
	}

	public IEnumerable<ObjectModelHeader> ReadS5HeaderList(int count)
	{
		for (var i = 0; i < count; ++i)
		{
			var header = ReadS5Header();
			if (header != null)
			{
				yield return header;
			}
		}
	}

	public IEnumerable<ObjectModelHeader> ReadS5HeaderList()
	{
		while (PeekByte() != LocoConstants.Terminator)
		{
			var header = ReadS5Header();
			if (header != null)
			{
				yield return header;
			}
		}

		SkipTerminator();
	}

	public ObjectModelHeader? ReadS5Header()
	{
		var header = S5Header.Read(ReadBytes(S5Header.StructLength));
		// vanilla objects will have sourcegameflag == 0 and checksum == 0. custom objects will have a checksum specified - may need custom handling
		return header.Checksum != 0 || header.Flags != 255
			? new ObjectModelHeader(
				header.Name,
				header.ObjectType.Convert(),
				header.ObjectSource.Convert(header.Name, header.Checksum),
				header.Checksum)
			: default;
	}

	public List<uint8_t> ReadBuildingHeights(int count)
		=> [.. ReadBytes(count)];

	public BuildingPartAnimation ReadBuildingPartAnimation()
		=> new()
		{
			NumFrames = ReadByte(),
			AnimationSpeed = ReadByte(),
		};

	public List<BuildingPartAnimation> ReadBuildingAnimations(int count)
	{
		List<BuildingPartAnimation> result = [];

		for (var i = 0; i < count; ++i)
		{
			result.Add(ReadBuildingPartAnimation());
		}

		return result;
	}

	public List<BuildingVariation> ReadBuildingVariations(int count)
	{
		var result = new List<BuildingVariation>();

		for (var i = 0; i < count; ++i)
		{
			List<uint8_t> partIndices = [];
			uint8_t b;
			while ((b = ReadByte()) != LocoConstants.Terminator)
			{
				partIndices.Add(b);
			}

			result.Add(new BuildingVariation { PartIndices = partIndices });
		}

		return result;
	}

	public SoundEffectWaveFormat ReadSoundEffect()
		=> new()
		{
			WaveFormatTag = ReadInt16(),
			Channels = ReadInt16(),
			SampleRate = ReadInt32(),
			AverageBytesPerSecond = ReadInt32(),
			BlockAlign = ReadInt16(),
			BitsPerSample = ReadInt16(),
			ExtraSize = ReadInt16()
		};

	public IEnumerable<VehicleObjectCar> ReadCarComponents(int count)
	{
		for (var i = 0; i < count; ++i)
		{
			yield return new VehicleObjectCar()
			{
				FrontBogiePosition = ReadByte(),
				BackBogiePosition = ReadByte(),
				FrontBogieSpriteIndex = ReadByte(),
				BackBogieSpriteIndex = ReadByte(),
				BodySpriteIndex = ReadByte(),
				EmitterHorizontalOffset = ReadByte(),
			};
		}
	}

	public IEnumerable<BodySprite> ReadBodySprites(int count)
	{
		for (var i = 0; i < count; ++i)
		{
			yield return new BodySprite
			{
				NumFlatRotationFrames = ReadByte(),
				NumSlopedRotationFrames = ReadByte(),
				NumAnimationFrames = ReadByte(),
				NumCargoLoadFrames = ReadByte(),
				NumCargoFrames = ReadByte(),
				NumRollFrames = ReadByte(),
				HalfLength = ReadByte(),
				Flags = (BodySpriteFlags)ReadByte(),
			};

			SkipBytes(6); // Width, HeightNegative, HeightPositive, FlatYawAccuracy, SlopedYawAccuracy, NumPermutationsPerRotation
			SkipImageId(4); // image ids not part of object definition
		}
	}

	public IEnumerable<BogieSprite> ReadBogieSprites(int count)
	{
		for (var i = 0; i < count; ++i)
		{
			yield return new BogieSprite
			{
				NumAnimationFrames = ReadByte(),
				Flags = (BogieSpriteFlags)ReadByte(),
				Width = ReadByte(),
				HeightNegative = ReadByte(),
				HeightPositive = ReadByte(),
			};

			SkipBytes(1); // NumFramesPerRotation is not part of object definition, its calculated on load
			SkipImageId(3); // image ids not part of object definition
		}
	}

	public IEnumerable<EmitterAnimation> ReadEmitterAnimations(int count)
	{
		for (var i = 0; i < count; ++i)
		{
			SkipByte(); // object_id
			var emitterAnimation = new EmitterAnimation
			{
				EmitterVerticalPos = ReadByte(),
				Type = (EmitterAnimationType)ReadByte(),
			};

			// The file always carries the full fixed-size emitter array (empty slots included) and the stream
			// is advanced past every slot, but only slots with an animation are surfaced: the object model,
			// database and DTOs hold the real emitters, not the DAT layer's padding.
			if (emitterAnimation.Type != EmitterAnimationType.None)
			{
				yield return emitterAnimation;
			}
		}
	}

	public FrictionSound ReadFrictionSound()
		=> new()
		{
			MinSpeed = ReadInt32(),
			SpeedFreqFactor = ReadByte(),
			BaseFrequency = ReadUInt16(),
			SpeedVolumeFactor = ReadByte(),
			BaseVolume = ReadByte(),
			MaxVolume = ReadByte(),
		};

	public SimpleMotorSound ReadSimpleMotorSound()
		=> new()
		{
			IdleFrequency = ReadUInt16(),
			IdleVolume = ReadByte(),
			CoastingFrequency = ReadUInt16(),
			CoastingVolume = ReadByte(),
			AccelerationBaseFrequency = ReadUInt16(),
			AccelerationVolume = ReadByte(),
			FreqIncreaseStep = ReadUInt16(),
			FreqDecreaseStep = ReadUInt16(),
			VolumeIncreaseStep = ReadByte(),
			VolumeDecreaseStep = ReadByte(),
			SpeedFrequencyFactor = ReadByte(),
		};

	public GearboxMotorSound ReadGearboxMotorSound()
		=> new()
		{
			IdleFrequency = ReadUInt16(),
			IdleVolume = ReadByte(),
			FirstGearFrequency = ReadUInt16(),
			FirstGearSpeed = ReadInt16(),
			SecondGearFrequencyOffset = ReadUInt16(),
			SecondGearSpeed = ReadInt16(),
			ThirdGearFrequencyOffset = ReadUInt16(),
			ThirdGearSpeed = ReadInt16(),
			FourthGearFrequencyOffset = ReadUInt16(),
			CoastingVolume = ReadByte(),
			AcceleratingVolume = ReadByte(),
			FreqIncreaseStep = ReadUInt16(),
			FreqDecreaseStep = ReadUInt16(),
			VolumeIncreaseStep = ReadByte(),
			VolumeDecreaseStep = ReadByte(),
			SpeedFrequencyFactor = ReadByte(),
		};

	public CargoOffset[][][] ReadCargoOffsets()
	{
		const int rotationSize = 4;
		const int nibbleSize = 4;

		var result = new CargoOffset[rotationSize][][];

		for (var i = 0; i < rotationSize; ++i)
		{
			result[i] = new CargoOffset[nibbleSize][];
			for (var j = 0; j < nibbleSize; ++j)
			{
				result[i][j] = ReadCargoOffsetGroup().Offsets;
			}
		}

		return result;
	}

	public CargoOffsetGroup ReadCargoOffsetGroup()
	{
		var z = ReadSByte();
		var offsets = new List<CargoOffset>(15 /*Constants.MaxStationCargoDensity*/);

		while (PeekByte() != LocoConstants.Terminator)
		{
			offsets.Add(new CargoOffset
			{
				A = new Pos3 { X = ReadSByte(), Y = ReadSByte(), Z = z },
				B = new Pos3 { X = ReadSByte(), Y = ReadSByte(), Z = z },
			});
		}

		// 4 terminators!!
		SkipTerminator();
		SkipTerminator();
		SkipTerminator();
		SkipTerminator();

		return new CargoOffsetGroup
		{
			Z = z,
			Offsets = [.. offsets],
		};
	}
}
