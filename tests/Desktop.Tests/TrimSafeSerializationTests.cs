using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels;
using Definitions.ObjectModels.Objects.Building;
using Definitions.ObjectModels.Objects.Common;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using NUnit.Framework;
using System.Text.Json;

namespace Tests;

[TestFixture]
public class TrimSafeSerializationTests
{
	[Test]
	public void DefinitionsJsonContext_RoundTripsLocoObjectAndResolvesConcreteTypes()
	{
		var building = new BuildingObject { CostIndex = 3, DesignedYear = 1950 };
		building.BuildingComponents.BuildingHeights = [1, 2];
		building.BuildingComponents.BuildingAnimations = [new BuildingPartAnimation { NumFrames = 1, AnimationSpeed = 1 }, new BuildingPartAnimation { NumFrames = 2, AnimationSpeed = 2 }];
		building.BuildingComponents.BuildingVariations = [[0], [1]];

		var original = new LocoObject(ObjectType.Building, building, new StringTable(), imageTable: null);

		var json = JsonSerializer.Serialize(original, DefinitionsJsonContext.Default.LocoObject);
		Assert.That(json, Does.Contain("\"ObjectClrType\""));

		var roundTripped = JsonSerializer.Deserialize(json, DefinitionsJsonContext.Default.LocoObject);
		Assert.That(roundTripped, Is.Not.Null);
		Assert.That(roundTripped!.Object, Is.TypeOf<BuildingObject>());
		Assert.That(((BuildingObject)roundTripped.Object).DesignedYear, Is.EqualTo(1950));

		foreach (var type in ObjectTypeMapping.AllStructTypes)
		{
			Assert.That(ObjectTypeMapping.ResolveStructType(type.FullName!), Is.EqualTo(type));
			Assert.That(ObjectTypeMapping.ResolveStructType(type.AssemblyQualifiedName!), Is.EqualTo(type));
		}
	}

	[Test]
	public void WebJsonContext_RoundTripsPolymorphicDto()
	{
		var original = new DtoObjectPostResponse(
			Id: 42UL,
			Name: "BLDCTY28",
			DisplayName: "City Building",
			DatChecksum: 123456u,
			Description: null,
			ObjectSource: ObjectSource.Custom,
			ObjectType: ObjectType.Building,
			VehicleType: null,
			Availability: ObjectAvailability.Available,
			CreatedDate: null,
			ModifiedDate: null,
			UploadedDate: new DateOnly(2026, 1, 3),
			Licence: null,
			Authors: [],
			Tags: [],
			ObjectPacks: [],
			DatObjects: [],
			StringTable: new DtoStringTableDescriptor(new(), 42UL),
			SubObject: new DtoObjectBuilding { Id = 42UL, CostIndex = 3, ProducedQuantity = [1, 2] });

		var json = JsonSerializer.Serialize(original, WebJsonContext.Default.DtoObjectPostResponse);
		Assert.That(json, Does.Contain("\"$type\":\"building\""));

		var roundTripped = JsonSerializer.Deserialize(json, WebJsonContext.Default.DtoObjectPostResponse);
		Assert.That(roundTripped, Is.Not.Null);
		Assert.That(roundTripped!.SubObject, Is.TypeOf<DtoObjectBuilding>());
		Assert.That(roundTripped.SubObject!.Id, Is.EqualTo(42UL));
	}
}
