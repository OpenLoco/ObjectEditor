using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using ObjectService.Web.Services;
using NUnit.Framework;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class ObjectBrowseServiceTests
{
	private static DtoObjectEntry Entry(
		ulong id,
		string internalName,
		string displayName = "",
		ObjectType type = ObjectType.Vehicle,
		ObjectSource source = ObjectSource.Custom,
		ObjectAvailability availability = ObjectAvailability.Available,
		VehicleType? vehicleType = null,
		uint? checksum = 100,
		DateOnly? uploaded = null,
		string? description = null)
		=> new(
			id,
			internalName,
			displayName,
			checksum,
			description,
			source,
			type,
			vehicleType,
			availability,
			null,
			null,
			uploaded ?? new DateOnly(2024, 1, 1));

	private static readonly DtoObjectEntry[] Sample =
	[
		Entry(1, "TRAIN_A", "Alpha Train", type: ObjectType.Vehicle, vehicleType: VehicleType.Train, uploaded: new DateOnly(2024, 3, 1), description: "Fast express"),
		Entry(2, "BUS_B", "Bravo Bus", type: ObjectType.Vehicle, vehicleType: VehicleType.Bus, uploaded: new DateOnly(2024, 2, 1), description: "City transport"),
		Entry(3, "BUILD_C", "Charlie Building", type: ObjectType.Building, uploaded: new DateOnly(2024, 4, 1)),
		Entry(4, "VANILLA_1", "Vanilla Steam", type: ObjectType.Vehicle, source: ObjectSource.LocomotionSteam, availability: ObjectAvailability.Unavailable, vehicleType: VehicleType.Train, checksum: null),
		Entry(5, "MISSING_1", "Missing Custom", source: ObjectSource.Custom, availability: ObjectAvailability.Missing, checksum: 555, uploaded: new DateOnly(2024, 5, 1)),
		Entry(6, "TRAIN_Z", "Zulu Train", type: ObjectType.Vehicle, vehicleType: VehicleType.Train, uploaded: new DateOnly(2024, 1, 1), description: "Steam express"),
	];

	[Test]
	public void ClampPageSize_ClampsToTwelveThroughOneHundred()
	{
		Assert.That(ObjectBrowseService.ClampPageSize(1), Is.EqualTo(12));
		Assert.That(ObjectBrowseService.ClampPageSize(48), Is.EqualTo(48));
		Assert.That(ObjectBrowseService.ClampPageSize(500), Is.EqualTo(100));
	}

	[Test]
	public void Browse_SortsDownloadableFirst_ThenUploadedDateDesc_ThenInternalNameAsc()
	{
		var result = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery());

		Assert.That(result.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 3, 1, 2, 6, 5, 4 }));
		Assert.That(result.TotalCount, Is.EqualTo(6));
		Assert.That(result.FilteredCount, Is.EqualTo(6));
	}

	[Test]
	public void Browse_FiltersByObjectTypeAndVehicleType()
	{
		var vehicles = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { ObjectType = ObjectType.Vehicle });
		Assert.That(vehicles.FilteredCount, Is.EqualTo(5));

		var trains = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { VehicleType = VehicleType.Train });
		Assert.That(trains.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 1, 6, 4 }));
	}

	[Test]
	public void Browse_FiltersBySourceAndDownloadable()
	{
		var vanilla = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { ObjectSource = ObjectSource.LocomotionSteam });
		Assert.That(vanilla.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 4 }));

		var downloadable = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { CanDownloadOnly = true });
		Assert.That(downloadable.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 3, 1, 2, 6 }));
	}

	[Test]
	public void Browse_SearchesCaseInsensitivelyAcrossNameDisplayNameAndDescription()
	{
		var byInternalName = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { Search = "train_a" });
		Assert.That(byInternalName.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 1 }));

		var byDisplayName = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { Search = "CHARLIE" });
		Assert.That(byDisplayName.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 3 }));

		var byDescription = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { Search = "express" });
		Assert.That(byDescription.Items.Select(e => e.Id), Is.EqualTo(new ulong[] { 1, 6 }));
	}

	[Test]
	public void Browse_ClampsPageSizeAndPageNumber()
	{
		var small = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { PageSize = 1 });
		Assert.That(small.PageSize, Is.EqualTo(12));

		var large = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { PageSize = 999 });
		Assert.That(large.PageSize, Is.EqualTo(100));

		var beyondEnd = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { Page = 99, PageSize = 12 });
		Assert.That(beyondEnd.Page, Is.EqualTo(1));
		Assert.That(beyondEnd.TotalPages, Is.EqualTo(1));

		var negative = ObjectBrowseService.Browse(Sample, new ObjectBrowseQuery { Page = -5 });
		Assert.That(negative.Page, Is.EqualTo(1));
	}

	[Test]
	public void Browse_PagesItemsWithDefaultPageSize()
	{
		var many = Enumerable.Range(1, 60)
			.Select(i => Entry((ulong)i, $"OBJ_{i:D3}", uploaded: new DateOnly(2024, 1, 1)))
			.ToList();

		var first = ObjectBrowseService.Browse(many, new ObjectBrowseQuery());
		Assert.That(first.PageSize, Is.EqualTo(48));
		Assert.That(first.TotalPages, Is.EqualTo(2));
		Assert.That(first.Items, Has.Count.EqualTo(48));

		var second = ObjectBrowseService.Browse(many, new ObjectBrowseQuery { Page = 2 });
		Assert.That(second.Items, Has.Count.EqualTo(12));
		Assert.That(second.Items[0].InternalName, Is.EqualTo("OBJ_049"));
	}

	[Test]
	public void ResolveTitle_FallsBackToInternalNameWhenDisplayNameBlank()
	{
		Assert.That(ObjectBrowseService.ResolveTitle(Entry(1, "RAW", "Nice Name")), Is.EqualTo("Nice Name"));
		Assert.That(ObjectBrowseService.ResolveTitle(Entry(1, "RAW", "  ")), Is.EqualTo("RAW"));
	}

	[Test]
	public void CountByTypeAndVehicleType_GroupsOnlyMatchingEntries()
	{
		var byType = ObjectBrowseService.CountByType(Sample);
		Assert.That(byType[ObjectType.Vehicle], Is.EqualTo(5));
		Assert.That(byType[ObjectType.Building], Is.EqualTo(1));

		var byVehicle = ObjectBrowseService.CountByVehicleType(Sample);
		Assert.That(byVehicle[VehicleType.Train], Is.EqualTo(3));
		Assert.That(byVehicle[VehicleType.Bus], Is.EqualTo(1));
	}
}