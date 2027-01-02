using Definitions.DTO;
using Definitions.ObjectModels.Types;
using NUnit.Framework;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class MissingObjectsAdminRoutesTest
{
	const string MissingUrl = "/v2/objects/missing";

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	[Test]
	public async Task Admin_CanCreateEditListAndDeleteMissingObjects()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using (var create = await admin.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "MISSING1", 1234, ObjectType.Vehicle)))
		{
			Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Created), await create.Content.ReadAsStringAsync());
			var created = await create.Content.ReadFromJsonAsync<DtoObjectMissingEntry>();
			Assert.That(created, Is.Not.Null);
			Assert.That(created!.DatName, Is.EqualTo("MISSING1"));

			var list = await admin.GetFromJsonAsync<DtoObjectMissingEntry[]>(MissingUrl);
			Assert.That(list!.Any(x => x.Id == created.Id), Is.True);

			using var update = await admin.PutAsJsonAsync($"{MissingUrl}/{created.Id}", new DtoObjectMissingEntry(created.Id, "MISSING1-RENAMED", 4321, ObjectType.Bridge));
			Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.Accepted), await update.Content.ReadAsStringAsync());
			var updated = await update.Content.ReadFromJsonAsync<DtoObjectMissingEntry>();
			Assert.That(updated!.DatName, Is.EqualTo("MISSING1-RENAMED"));
			Assert.That(updated.ObjectType, Is.EqualTo(ObjectType.Bridge));

			using var delete = await admin.DeleteAsync($"{MissingUrl}/{created.Id}");
			Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			using var afterDelete = await admin.GetAsync($"{MissingUrl}/{created.Id}");
			Assert.That(afterDelete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		}
	}

	[Test]
	public async Task Admin_And_ExistingAuthenticatedPermission_CoverValidationAndAuthorization()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));
		using var user = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "missinguser"));

		// Anonymous writes are still denied.
		using (var anonCreate = await anon.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "ANON", 123, ObjectType.Vehicle)))
		{
			Assert.That(anonCreate.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		}

		// Existing permissions intentionally allow any signed-in user to manage missing objects.
		using (var userCreate = await user.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "USERMISSING", 555, ObjectType.Vehicle)))
		{
			Assert.That(userCreate.StatusCode, Is.EqualTo(HttpStatusCode.Created), await userCreate.Content.ReadAsStringAsync());
		}

		// Backend validation: zero checksum and duplicate pair are rejected.
		using (var zeroChecksum = await admin.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "ZERO", 0, ObjectType.Vehicle)))
		{
			Assert.That(zeroChecksum.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		using (var first = await admin.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "DUP", 777, ObjectType.Vehicle)))
		{
			Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created), await first.Content.ReadAsStringAsync());
		}

		using (var duplicate = await admin.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "DUP", 777, ObjectType.Vehicle)))
		{
			Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
		}
	}

	[Test]
	public async Task MissingObjectWrites_AreBlockedByDynamicBackendReadOnly()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using (var enable = await admin.PutAsJsonAsync("/v2/server/settings", new DtoServerSettingsUpdate(null, true, null)))
		{
			Assert.That(enable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await enable.Content.ReadAsStringAsync());
		}

		using var blocked = await admin.PostAsJsonAsync(MissingUrl, new DtoObjectMissingEntry(0, "READONLY", 999, ObjectType.Vehicle));
		Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable), await blocked.Content.ReadAsStringAsync());
		Assert.That(await blocked.Content.ReadAsStringAsync(), Does.Contain("read-only").IgnoreCase);
	}
}
