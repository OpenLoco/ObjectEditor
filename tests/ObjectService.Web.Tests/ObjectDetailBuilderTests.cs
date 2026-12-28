using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.ObjectModels.Types;
using ObjectService.Web.Services;
using NUnit.Framework;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class ObjectDetailBuilderTests
{
	private static DtoObjectPostResponse CreateObject(
		Dictionary<string, Dictionary<LanguageId, string>>? table = null,
		string name = "RAW_NAME",
		string displayName = "",
		ObjectSource source = ObjectSource.Custom,
		ObjectAvailability availability = ObjectAvailability.Available,
		ICollection<DtoDatObjectEntry>? datObjects = null,
		IDtoSubObject? subObject = null)
		=> new(
			Id: 42,
			Name: name,
			DisplayName: displayName,
			DatChecksum: 1234,
			Description: null,
			ObjectSource: source,
			ObjectType: ObjectType.Vehicle,
			VehicleType: null,
			Availability: availability,
			CreatedDate: null,
			ModifiedDate: null,
			UploadedDate: new DateOnly(2024, 1, 1),
			Licence: null,
			Authors: [],
			Tags: [],
			ObjectPacks: [],
			DatObjects: datObjects ?? [],
			StringTable: new DtoStringTableDescriptor(table ?? [], 42),
			SubObject: subObject);

	[Test]
	public void ResolveDisplayName_PrefersStringTableEnglishUkThenUsThenOthers()
	{
		var table = new Dictionary<string, Dictionary<LanguageId, string>>
		{
			["Name"] = new()
			{
				[LanguageId.German] = "Deutsch",
				[LanguageId.English_US] = "Color",
				[LanguageId.English_UK] = "Colour",
			},
		};

		Assert.That(ObjectDetailBuilder.ResolveDisplayName(CreateObject(table, displayName: "Fallback")), Is.EqualTo("Colour"));
	}

	[Test]
	public void ResolveDisplayName_UsesLowerCaseNameKeyAndUsFallback()
	{
		var table = new Dictionary<string, Dictionary<LanguageId, string>>
		{
			["name"] = new() { [LanguageId.English_US] = "US Name", [LanguageId.French] = "Nom" },
		};

		Assert.That(ObjectDetailBuilder.ResolveDisplayName(CreateObject(table)), Is.EqualTo("US Name"));
	}

	[Test]
	public void ResolveDisplayName_FallsBackToDisplayNameThenName()
	{
		Assert.That(ObjectDetailBuilder.ResolveDisplayName(CreateObject(displayName: "Display")), Is.EqualTo("Display"));
		Assert.That(ObjectDetailBuilder.ResolveDisplayName(CreateObject(name: "Internal", displayName: "")), Is.EqualTo("Internal"));
	}

	[Test]
	public void BuildStringGroups_OrdersLanguagesEnglishUkUsThenEditionOrder()
	{
		var table = new Dictionary<string, Dictionary<LanguageId, string>>
		{
			["Name"] = new()
			{
				[LanguageId.German] = "Name DE",
				[LanguageId.French] = "Nom",
				[LanguageId.English_US] = "Name US",
				[LanguageId.English_UK] = "Name UK",
			},
			["Description"] = new()
			{
				[LanguageId.English_UK] = "Desc",
			},
		};

		var view = ObjectDetailBuilder.Build(CreateObject(table), null);

		Assert.That(view.StringGroups.Select(g => g.Key), Is.EqualTo(new[] { "Description", "Name" }));
		var nameGroup = view.StringGroups[1];
		Assert.That(nameGroup.Translations.Select(t => t.Language), Is.EqualTo(new[]
		{
			LanguageId.English_UK,
			LanguageId.English_US,
			LanguageId.French,
			LanguageId.German,
		}));
		Assert.That(nameGroup.Translations[0].LanguageLabel, Is.EqualTo("English (UK)"));
	}

	[Test]
	public void Build_FilesAreSortedAndOnlyDownloadableWhenCustomAvailable()
	{
		var files = new List<DtoDatObjectEntry>
		{
			new(2, "Z_TRAIN.dat", 222, 22, 42),
			new(1, "A_TRAIN.dat", 111, 11, 42),
		};
		var custom = ObjectDetailBuilder.Build(CreateObject(datObjects: files), null);
		Assert.That(custom.Files.Select(f => f.DatName), Is.EqualTo(new[] { "A_TRAIN.dat", "Z_TRAIN.dat" }));
		Assert.That(custom.PrimaryDatName, Is.EqualTo("A_TRAIN.dat"));
		Assert.That(custom.IsDownloadable, Is.True);
		Assert.That(custom.Files.All(f => f.CanDownload), Is.True);
		Assert.That(custom.Files[0].DownloadUrl, Is.EqualTo("/files/objects/42/file"));
		Assert.That(custom.Files[0].ApiUrl, Is.EqualTo("/v2/objects/42"));

		var vanilla = ObjectDetailBuilder.Build(
			CreateObject(datObjects: files, source: ObjectSource.LocomotionSteam, availability: ObjectAvailability.Unavailable),
			null);
		Assert.That(vanilla.IsDownloadable, Is.False);
		Assert.That(vanilla.Files.All(f => !f.CanDownload), Is.True);
		Assert.That(vanilla.ImagesEmptyMessage, Is.EqualTo("Images are not available for vanilla or unavailable objects."));
	}

	[Test]
	public void Build_ImagesAreOrderedByIndexWithRoutes()
	{
		var metadata = new DtoObjectImageMetadata(2,
		[
			new DtoObjectImageFrame(3, 64, 48),
			new DtoObjectImageFrame(0, 32, 16),
		]);

		var view = ObjectDetailBuilder.Build(CreateObject(), metadata);

		Assert.That(view.Images.Select(i => i.Index), Is.EqualTo(new[] { 0, 3 }));
		Assert.That(view.Images[0].ImageUrl, Is.EqualTo("/files/objects/42/images/0"));
		Assert.That(view.Images[0].Width, Is.EqualTo(32));
		Assert.That(view.ImagesEmptyMessage, Is.EqualTo("No renderable images were returned by the public API for this object."));
	}

	[Test]
	public void Build_EmptyObjectHasDashPrimaryNameAndNullJson()
	{
		var view = ObjectDetailBuilder.Build(CreateObject(), null);
		Assert.That(view.PrimaryDatName, Is.EqualTo("-"));
		Assert.That(view.SubObjectJson, Is.EqualTo("null"));
	}
}