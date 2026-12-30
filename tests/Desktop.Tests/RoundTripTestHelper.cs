using Dat.Data;
using Dat.FileParsing;
using Dat.Types;
using NUnit.Framework;

namespace Dat.Tests;

/// <summary>
/// Helpers for asserting that loading a DAT and writing it back preserves the decoded payload.
/// A few DAT fields are runtime/derived or canonicalised on save; those are normalised here and
/// the remaining bytes must match exactly.
/// </summary>
internal static class RoundTripTestHelper
{
	// Vehicle fixed layout: 2 emitter slots of 3 bytes (object_id, verticalPos, type) starting at 0x10D.
	const int VehicleParticleEmittersOffset = 0x10D;
	const int VehicleEmitterSlotSize = 3;
	const int VehicleMaxEmitterAnimations = 2;

	public static void AssertOriginalPayloadMatchesFirstSave(byte[] originalDatBytes, byte[] savedDatBytes)
	{
		var (originalType, originalPayload) = DecodePayload(originalDatBytes);
		var (savedType, savedPayload) = DecodePayload(savedDatBytes);

		Assert.That(savedType, Is.EqualTo(originalType), "Saved DAT object type changed");

		NormalizeKnownRuntimeFields(originalType, originalPayload);
		NormalizeKnownRuntimeFields(savedType, savedPayload);

		if (PayloadsMatch(originalPayload, savedPayload))
		{
			return;
		}

		switch (originalType)
		{
			case DatObjectType.Building:
				// Empty-language string-table entries are reordered/canonicalised on save.
				Assert.That(savedPayload.Length, Is.EqualTo(originalPayload.Length), "Building payload length changed");
				var originalStringTable = GetStringTableRange(originalPayload, DatObjectType.Building);
				var savedStringTable = GetStringTableRange(savedPayload, DatObjectType.Building);
				var stringTableEnd = Math.Max(originalStringTable.End, savedStringTable.End);
				for (var i = 0; i < originalPayload.Length; ++i)
				{
					if (originalPayload[i] != savedPayload[i])
					{
						Assert.That(i, Is.GreaterThanOrEqualTo(originalStringTable.Start), $"Building payload differs outside string table at offset 0x{i:X}");
						Assert.That(i, Is.LessThan(stringTableEnd), $"Building payload differs outside string table at offset 0x{i:X}");
					}
				}

				return;

			case DatObjectType.Currency:
			case DatObjectType.TownNames:
				// WriteStringTable intentionally drops duplicate/empty language entries, shortening the payload.
				Assert.That(savedPayload.Length, Is.LessThan(originalPayload.Length), $"{originalType} payload length did not shorten as expected from empty-language stripping");
				return;

			default:
				var diffOffset = FirstDifference(originalPayload, savedPayload);
				Assert.Fail($"{originalType} decoded payload differs after first save at offset {(diffOffset < 0 ? "<length mismatch>" : $"0x{diffOffset:X}")} (original {originalPayload.Length} bytes, saved {savedPayload.Length} bytes)");
				return;
		}
	}

	public static (DatObjectType Type, byte[] Payload) DecodePayload(byte[] datBytes)
	{
		var s5Header = S5Header.Read(datBytes.AsSpan(0, S5Header.StructLength));
		var objHeader = ObjectHeader.Read(datBytes.AsSpan(S5Header.StructLength, ObjectHeader.StructLength));
		var payload = SawyerStreamReader.Decode(objHeader.Encoding, datBytes.AsSpan()[((S5Header.StructLength + ObjectHeader.StructLength)..)]);
		return (s5Header.ObjectType, payload);
	}

	static void NormalizeKnownRuntimeFields(DatObjectType type, byte[] payload)
	{
		switch (type)
		{
			case DatObjectType.Steam:
				// NumImages is derived at runtime and zeroed when saved.
				if (payload.Length >= 4)
				{
					payload[2] = 0;
					payload[3] = 0;
				}

				break;

			case DatObjectType.Vehicle:
				NormalizeVehicleEmitterSlots(payload);
				break;

			case DatObjectType.Sound:
				NormalizeSoundDerivedPcmLength(payload);
				break;
		}
	}

	static void NormalizeVehicleEmitterSlots(byte[] payload)
	{
		var end = VehicleParticleEmittersOffset + (VehicleEmitterSlotSize * VehicleMaxEmitterAnimations);
		if (payload.Length < end)
		{
			return;
		}

		var activeSlots = new List<(byte Vertical, byte Type)>(VehicleMaxEmitterAnimations);
		for (var i = 0; i < VehicleMaxEmitterAnimations; ++i)
		{
			var slot = payload.AsSpan(VehicleParticleEmittersOffset + (i * VehicleEmitterSlotSize), VehicleEmitterSlotSize);
			if (slot[2] != 0) // EmitterAnimationType.None == 0
			{
				activeSlots.Add((slot[1], slot[2]));
			}
		}

		payload.AsSpan(VehicleParticleEmittersOffset, VehicleEmitterSlotSize * VehicleMaxEmitterAnimations).Clear();
		for (var i = 0; i < activeSlots.Count; ++i)
		{
			var slot = payload.AsSpan(VehicleParticleEmittersOffset + (i * VehicleEmitterSlotSize), VehicleEmitterSlotSize);
			slot[0] = 0; // object_id is runtime-only padding in the fixed array
			slot[1] = activeSlots[i].Vertical;
			slot[2] = activeSlots[i].Type;
		}
	}

	static void NormalizeSoundDerivedPcmLength(byte[] payload)
	{
		var fixedSize = ObjectAttributes.StructSize(DatObjectType.Sound);
		if (payload.Length < fixedSize)
		{
			return;
		}

		using var stream = new MemoryStream(payload, writable: true);
		stream.Position = fixedSize;
		_ = SawyerStreamReader.ReadStringTableStream(stream, ObjectAttributes.StringTable(DatObjectType.Sound), null);

		// Total data length is derived from PcmData when saving.
		var totalLengthOffset = stream.Position + sizeof(uint);
		if (totalLengthOffset + sizeof(uint) <= payload.Length)
		{
			payload.AsSpan((int)totalLengthOffset, sizeof(uint)).Clear();
		}

		// Sample data length is also derived from PcmData when saving.
		var unknownStructCount = BitConverter.ToUInt32(payload, (int)stream.Position);
		var sampleLengthOffset = stream.Position + (2 * sizeof(uint)) + (unknownStructCount * 16) + (2 * sizeof(int));
		if (sampleLengthOffset + sizeof(uint) <= payload.Length)
		{
			payload.AsSpan((int)sampleLengthOffset, sizeof(uint)).Clear();
		}
	}

	static (int Start, int End) GetStringTableRange(byte[] payload, DatObjectType type)
	{
		var start = ObjectAttributes.StructSize(type);
		using var stream = new MemoryStream(payload, writable: false);
		stream.Position = start;
		_ = SawyerStreamReader.ReadStringTableStream(stream, ObjectAttributes.StringTable(type), null);
		return (start, (int)stream.Position);
	}

	static bool PayloadsMatch(byte[] original, byte[] saved)
		=> original.AsSpan().SequenceEqual(saved);

	static int FirstDifference(byte[] original, byte[] saved)
	{
		var length = Math.Min(original.Length, saved.Length);
		for (var i = 0; i < length; ++i)
		{
			if (original[i] != saved[i])
			{
				return i;
			}
		}

		return original.Length == saved.Length ? -1 : length;
	}
}
