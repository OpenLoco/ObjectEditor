using Common;
using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using Index;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService;
using ObjectService.Services;
using ObjectService.Tests.Integration;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;
using WebRoutes = Definitions.Web.Routes;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class ObjectAvailabilityRoutesTest
{
	const string AvailabilityUrl = "/v2/objects/availability";

	ExternalAuthIntegrationFactory _factory = null!;
	ServerFolderManager _sfm = null!;

	[SetUp]
	public async Task SetUp()
	{
		_factory = new ExternalAuthIntegrationFactory();
		await SeedAsync(_factory, withFile: true);
	}

	[TearDown]
	public void TearDown() => _factory.Dispose();

	async Task SeedAsync(ExternalAuthIntegrationFactory factory, bool withFile)
	{
		_sfm = factory.Services.GetRequiredService<ServerFolderManager>();
		using var scope = factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		db.Objects.AddRange(
			new TblObject { Id = 1, Name = "custom-one", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available },
			new TblObject { Id = 2, Name = "vanilla-one", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.LocomotionSteam, Availability = ObjectAvailability.Unavailable },
			new TblObject { Id = 3, Name = "custom-two", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Unavailable });
		db.DatObjects.Add(new TblDatObject { Id = 1, ObjectId = 1, DatName = "CUSTOM1", DatChecksum = 111, xxHash3 = 222 });
		await db.SaveChangesAsync();

		if (withFile)
		{
			var relative = Path.Combine(ServerFolderManager.CustomFolderName, "custom-one.dat");
			await File.WriteAllTextAsync(Path.Combine(_sfm.ObjectsFolder, relative), "dummy dat content");
			lock (_sfm.ObjectIndex)
			{
				_sfm.ObjectIndex.AddEntry(new ObjectIndexEntry("CUSTOM1", relative, 1, 111, 222, ObjectType.Vehicle, ObjectSource.Custom, null, null));
			}
		}
	}

	static async Task<HttpClient> AdminClientAsync(ExternalAuthIntegrationFactory factory)
	{
		using var anon = CreateClient(factory);
		return CreateClient(factory, await LoginAdminAsync(anon));
	}

	[Test]
	public async Task AvailabilityEndpoints_RequireAdmin()
	{
		using var anon = CreateClient(_factory);
		using var user = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "availabilityuser"));

		foreach (var (method, url, body) in new (HttpMethod, string, HttpContent?)[]
		{
			(HttpMethod.Get, AvailabilityUrl, null),
			(HttpMethod.Get, $"{AvailabilityUrl}/1", null),
			(HttpMethod.Put, $"{AvailabilityUrl}/1", JsonContent.Create(new DtoObjectAvailabilityUpdate(true))),
			(HttpMethod.Post, $"{AvailabilityUrl}{WebRoutes.Bulk}", JsonContent.Create(new DtoObjectAvailabilityBulkUpdate([1], true))),
		})
		{
			using var anonRequest = new HttpRequestMessage(method, url) { Content = body };
			using var anonResponse = await anon.SendAsync(anonRequest);
			Assert.That(anonResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), $"anonymous {method} {url}");

			using var userRequest = new HttpRequestMessage(method, url)
			{
				Content = body is null ? null : new StringContent(await body.ReadAsStringAsync(), System.Text.Encoding.UTF8, "application/json"),
			};
			using var userResponse = await user.SendAsync(userRequest);
			Assert.That(userResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), $"regular user {method} {url}");
		}
	}

	[Test]
	public async Task ListAvailability_ReportsEffectiveDiskAndOverrideSeparately()
	{
		using var admin = await AdminClientAsync(_factory);

		var items = await admin.GetFromJsonAsync<DtoObjectAvailability[]>(AvailabilityUrl);

		Assert.That(items, Is.Not.Null);
		var custom = items!.Single(x => x.Id == 1);
		var vanilla = items.Single(x => x.Id == 2);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(custom.Availability, Is.EqualTo(ObjectAvailability.Available));
			Assert.That(custom.DiskAvailability, Is.EqualTo(ObjectAvailability.Available));
			Assert.That(custom.AvailabilityOverride, Is.Null);
			Assert.That(custom.FileExistsOnDisk, Is.True);
			Assert.That(custom.DisplayName, Is.EqualTo("CUSTOM1"));

			Assert.That(vanilla.Availability, Is.EqualTo(ObjectAvailability.Unavailable));
			Assert.That(vanilla.DiskAvailability, Is.EqualTo(ObjectAvailability.Unavailable));
			Assert.That(vanilla.AvailabilityOverride, Is.Null);
		}
	}

	[Test]
	public async Task SetOverride_UnavailableKeepsDiskAvailable_AndBlocksDownloads()
	{
		using var admin = await AdminClientAsync(_factory);

		using var setUnavailable = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(false));
		Assert.That(setUnavailable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await setUnavailable.Content.ReadAsStringAsync());
		var updated = await setUnavailable.Content.ReadFromJsonAsync<DtoObjectAvailability>();
		Assert.That(updated, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(updated!.Availability, Is.EqualTo(ObjectAvailability.Unavailable));
			Assert.That(updated.DiskAvailability, Is.EqualTo(ObjectAvailability.Available), "disk existence must stay separate from the admin override");
			Assert.That(updated.AvailabilityOverride, Is.EqualTo(false));
			Assert.That(updated.FileExistsOnDisk, Is.True);
		}

		using (var file = await admin.GetAsync("/v2/objects/1/file"))
		{
			Assert.That(file.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "an unavailable object must not be downloadable");
		}

		using (var metadata = await admin.GetAsync("/v2/objects/1/images/metadata"))
		{
			Assert.That(metadata.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), "an unavailable object must not expose images");
		}

		// Clearing the override restores the disk-derived available state.
		using var clear = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(null));
		Assert.That(clear.StatusCode, Is.EqualTo(HttpStatusCode.OK), await clear.Content.ReadAsStringAsync());
		var cleared = await clear.Content.ReadFromJsonAsync<DtoObjectAvailability>();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(cleared!.AvailabilityOverride, Is.Null);
			Assert.That(cleared.Availability, Is.EqualTo(ObjectAvailability.Available));
			Assert.That(cleared.DiskAvailability, Is.EqualTo(ObjectAvailability.Available));
		}

		// Marking available when the file is gone still separates override from disk existence.
		File.Delete(Path.Combine(_sfm.ObjectsFolder, ServerFolderManager.CustomFolderName, "custom-one.dat"));
		using var forceAvailable = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(true));
		var forced = await forceAvailable.Content.ReadFromJsonAsync<DtoObjectAvailability>();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(forced!.Availability, Is.EqualTo(ObjectAvailability.Available));
			Assert.That(forced.AvailabilityOverride, Is.EqualTo(true));
			Assert.That(forced.DiskAvailability, Is.EqualTo(ObjectAvailability.Unavailable));
			Assert.That(forced.FileExistsOnDisk, Is.False);
		}

		using var clearAgain = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(null));
		var restored = await clearAgain.Content.ReadFromJsonAsync<DtoObjectAvailability>();
		Assert.That(restored!.Availability, Is.EqualTo(ObjectAvailability.Unavailable), "clearing restores the actual disk-derived availability");
	}

	[Test]
	public async Task SetOverride_NonCustomOrMissing_IsRejected()
	{
		using var admin = await AdminClientAsync(_factory);

		using var nonCustom = await admin.PutAsJsonAsync($"{AvailabilityUrl}/2", new DtoObjectAvailabilityUpdate(false));
		Assert.That(nonCustom.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

		using var missing = await admin.PutAsJsonAsync($"{AvailabilityUrl}/999", new DtoObjectAvailabilityUpdate(false));
		Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}

	[Test]
	public async Task BulkSetOverride_UpdatesManyAndValidatesSelection()
	{
		using var admin = await AdminClientAsync(_factory);

		using var bulk = await admin.PostAsJsonAsync($"{AvailabilityUrl}{WebRoutes.Bulk}", new DtoObjectAvailabilityBulkUpdate([1, 3], false));
		Assert.That(bulk.StatusCode, Is.EqualTo(HttpStatusCode.OK), await bulk.Content.ReadAsStringAsync());
		var result = await bulk.Content.ReadFromJsonAsync<DtoObjectAvailabilityBulkResult>();
		Assert.That(result, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(result!.Updated, Is.EqualTo(2));
			Assert.That(result.Items.All(i => i.Availability == ObjectAvailability.Unavailable && i.AvailabilityOverride == false), Is.True);
		}

		using var withNonCustom = await admin.PostAsJsonAsync($"{AvailabilityUrl}{WebRoutes.Bulk}", new DtoObjectAvailabilityBulkUpdate([1, 2], false));
		Assert.That(withNonCustom.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

		using var withMissing = await admin.PostAsJsonAsync($"{AvailabilityUrl}{WebRoutes.Bulk}", new DtoObjectAvailabilityBulkUpdate([1, 999], false));
		Assert.That(withMissing.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

		using var empty = await admin.PostAsJsonAsync($"{AvailabilityUrl}{WebRoutes.Bulk}", new DtoObjectAvailabilityBulkUpdate([], false));
		Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
	}

	[Test]
	public async Task ObjectPut_CannotChangeAvailabilityOrAdminOverride()
	{
		using var admin = await AdminClientAsync(_factory);

		using (var markUnavailable = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(false)))
		{
			Assert.That(markUnavailable.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		}

		var request = new DtoObjectPostResponse(
			Id: 1,
			Name: "custom-one",
			DisplayName: "CUSTOM1",
			DatChecksum: 111,
			Description: "client says available",
			ObjectSource: ObjectSource.Custom,
			ObjectType: ObjectType.Vehicle,
			VehicleType: null,
			Availability: ObjectAvailability.Available,
			CreatedDate: null,
			ModifiedDate: null,
			UploadedDate: DateOnly.UtcToday,
			Licence: null,
			Authors: [],
			Tags: [],
			ObjectPacks: [],
			DatObjects: [],
			StringTable: new DtoStringTableDescriptor([], 1),
			SubObject: null);

		using var response = await admin.PutAsJsonAsync("/v2/objects/1", request);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());

		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		var row = await db.Objects.AsNoTracking().SingleAsync(x => x.Id == 1);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(row.Availability, Is.EqualTo(ObjectAvailability.Unavailable), "a normal object PUT must not change availability");
			Assert.That(row.AvailabilityOverride, Is.EqualTo(false), "a normal object PUT must not change the administrator override");
		}
	}

	[Test]
	public async Task AdminOverride_SurvivesFolderReconciliation()
	{
		using var admin = await AdminClientAsync(_factory);

		using (var markUnavailable = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(false)))
		{
			Assert.That(markUnavailable.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		}

		using (var scope = _factory.Services.CreateScope())
		{
			var service = scope.ServiceProvider.GetRequiredService<ObjectsFolderService>();
			await service.ReconcileAsync(CancellationToken.None);
		}

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var row = await db.Objects.AsNoTracking().SingleAsync(x => x.Id == 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(row.AvailabilityOverride, Is.EqualTo(false));
				Assert.That(row.Availability, Is.EqualTo(ObjectAvailability.Unavailable), "an admin unavailable override must survive reconciliation while the file is present");
			}
		}

		// Force available, then delete the file and reconcile: the override must keep the object's
		// effective availability as available even though the file vanished.
		using (var forceAvailable = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(true)))
		{
			Assert.That(forceAvailable.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		}

		File.Delete(Path.Combine(_sfm.ObjectsFolder, ServerFolderManager.CustomFolderName, "custom-one.dat"));
		using (var scope = _factory.Services.CreateScope())
		{
			var service = scope.ServiceProvider.GetRequiredService<ObjectsFolderService>();
			await service.ReconcileAsync(CancellationToken.None);
		}

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var row = await db.Objects.AsNoTracking().SingleAsync(x => x.Id == 1);
			using (Assert.EnterMultipleScope())
			{
				Assert.That(row.AvailabilityOverride, Is.EqualTo(true));
				Assert.That(row.Availability, Is.EqualTo(ObjectAvailability.Available), "a forced-available override must survive reconciliation");
			}
		}
	}

	[Test]
	public async Task UnavailableOverride_IsReflectedInListingsAndSkippedByPackDownloads()
	{
		using var admin = await AdminClientAsync(_factory);
		var entry = new DtoObjectEntry(1, "custom-one", "CUSTOM1", 111, null, ObjectSource.Custom, ObjectType.Vehicle, null, ObjectAvailability.Available, null, null, DateOnly.UtcToday);
		var packRequest = new DtoItemPackDescriptor<DtoObjectEntry>(0, "Availability Pack", "desc", null, null, DateOnly.UtcToday, [entry], [], [], null);

		using var create = await admin.PostAsJsonAsync("/v2/objectpacks", packRequest);
		Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created), await create.Content.ReadAsStringAsync());
		var pack = await create.Content.ReadFromJsonAsync<DtoItemPackEntry>();
		Assert.That(pack, Is.Not.Null);

		using (var before = await admin.GetAsync($"/v2/objectpacks/{pack!.Id}/file"))
		{
			Assert.That(before.IsSuccessStatusCode, Is.True);
			var bytes = await before.Content.ReadAsByteArrayAsync();
			using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
			Assert.That(archive.Entries, Has.Count.EqualTo(1), "an available indexed object must be included in the pack download");
		}

		using (var markUnavailable = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(false)))
		{
			Assert.That(markUnavailable.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		}

		using (var after = await admin.GetAsync($"/v2/objectpacks/{pack.Id}/file"))
		{
			Assert.That(after.IsSuccessStatusCode, Is.True);
			var bytes = await after.Content.ReadAsByteArrayAsync();
			using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
			Assert.That(archive.Entries, Is.Empty, "an unavailable object must be skipped by pack downloads");
		}

		var list = await admin.GetFromJsonAsync<DtoObjectEntry[]>("/v2/objects");
		Assert.That(list!.Single(o => o.Id == 1).Availability, Is.EqualTo(ObjectAvailability.Unavailable));
	}

	[Test]
	public async Task AdminAvailabilityOverrides_WorkWhileBackendReadOnly()
	{
		using var readOnlyFactory = new BackendReadOnlyFactory();
		await SeedAsync(readOnlyFactory, withFile: true);

		using var admin = await AdminClientAsync(readOnlyFactory);

		using var response = await admin.PutAsJsonAsync($"{AvailabilityUrl}/1", new DtoObjectAvailabilityUpdate(false));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
	}

	sealed class BackendReadOnlyFactory : ExternalAuthIntegrationFactory
	{
		protected override bool BackendReadOnly => true;
	}
}
