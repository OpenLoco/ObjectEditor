using Common;
using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Definitions.ObjectModels.Types;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class UserPackRoutesTest
{
	const string ObjectPacksUrl = "/v2/objectpacks";
	const string ScenarioPacksUrl = "/v2/scenariopacks";
	const string MeObjectPacksUrl = "/v2/me/objectpacks";
	const string MeScenarioPacksUrl = "/v2/me/scenariopacks";

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	async Task<HttpClient> CreateAndSeedAsync()
	{
		var anon = CreateClient(_factory);
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		db.Authors.AddRange(
			new TblAuthor { Id = 1, Name = "Linked Author" },
			new TblAuthor { Id = 2, Name = "Other Author" });
		db.Objects.Add(new TblObject
		{
			Id = 1,
			Name = "obj-one",
			ObjectType = ObjectType.Vehicle,
			ObjectSource = ObjectSource.Custom,
			Availability = ObjectAvailability.Available,
		});
		db.Scenarios.Add(new TblScenario
		{
			Id = 1,
			Name = "scenario-one",
			ObjectSource = ObjectSource.Custom,
			Availability = ObjectAvailability.Available,
		});
		await db.SaveChangesAsync();
		return anon;
	}

	async Task<DtoCurrentUser> GetMeAsync(HttpClient client)
	{
		using var response = await client.GetAsync(ManageMeUrl);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		var me = await response.Content.ReadFromJsonAsync<DtoCurrentUser>();
		Assert.That(me, Is.Not.Null);
		return me!;
	}

	async Task<(HttpClient Client, ulong UserId)> LoginStubAsync(HttpClient anon, string identity)
	{
		var token = await LoginWithStubAsync(anon, identity);
		var client = CreateClient(_factory, token);
		var me = await GetMeAsync(client);
		return (client, me.Id);
	}

	async Task<(HttpClient Client, ulong UserId)> RegisterLocalAsync(HttpClient anon, string userName)
	{
		var token = await RegisterAndLoginLocalAsync(anon, userName);
		var client = CreateClient(_factory, token);
		var me = await GetMeAsync(client);
		return (client, me.Id);
	}

	async Task<HttpClient> LoginAdminClientAsync(HttpClient anon)
	{
		var token = await LoginAdminAsync(anon);
		return CreateClient(_factory, token);
	}

	static async Task<DtoUserDetailDescriptor> LinkAuthorAsync(HttpClient admin, ulong userId, ulong authorId)
	{
		using var response = await admin.PostAsync($"/v2/users/{userId}/authors/{authorId}", null);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
	}

	static async Task<DtoUserDetailDescriptor> UnlinkAuthorAsync(HttpClient admin, ulong userId, ulong authorId)
	{
		using var response = await admin.DeleteAsync($"/v2/users/{userId}/authors/{authorId}");
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
	}

	static async Task<DtoUserDetailDescriptor> ToggleRoleAsync(HttpClient admin, ulong userId, string role)
	{
		using var response = await admin.PostAsJsonAsync($"/v2/users/{userId}/roles", new DtoUserRoleRequest(role));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
	}

	static async Task<DtoUserDetailDescriptor> ToggleClaimAsync(HttpClient admin, ulong userId, string claim)
	{
		using var response = await admin.PostAsJsonAsync($"/v2/users/{userId}/claims", new DtoUserClaimRequest(claim));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
	}

	static DtoItemPackDescriptor<DtoObjectEntry> ObjectPackRequest(string name, ICollection<DtoAuthorEntry>? authors = null) =>
		new(0, name, "desc", null, null, DateOnly.UtcToday, [], authors ?? [], [], null);

	static DtoObjectPackDescriptor ObjectPackUpdate(ulong id, string name, ICollection<DtoAuthorEntry>? authors = null) =>
		new(id, name, "updated desc", null, null, DateOnly.UtcToday, null, authors ?? [], [], []);

	static DtoItemPackDescriptor<DtoScenarioEntry> ScenarioPackRequest(string name, ICollection<DtoAuthorEntry>? authors = null, ICollection<DtoScenarioEntry>? items = null) =>
		new(0, name, "desc", null, null, DateOnly.UtcToday, items ?? [], authors ?? [], [], null);

	static DtoScenarioPackDescriptor ScenarioPackUpdate(ulong id, string name, ICollection<DtoAuthorEntry>? authors = null, ICollection<DtoItemRef>? scenarios = null) =>
		new(id, name, "updated desc", null, null, DateOnly.UtcToday, null, authors ?? [], [], scenarios ?? []);

	static async Task<ulong> CreatedPackIdAsync(HttpResponseMessage response, string baseRoute)
	{
		var body = await response.Content.ReadAsStringAsync();
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);
		var location = response.Headers.Location!;
		var path = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
		Assert.That(path, Does.StartWith($"/v2/{baseRoute}/"), body);
		return ulong.Parse(path[(path.LastIndexOf('/') + 1)..]);
	}

	static async Task<string?> ProblemDetailAsync(HttpResponseMessage response)
	{
		var body = await response.Content.ReadAsStringAsync();
		try
		{
			using var doc = JsonDocument.Parse(body);
			return doc.RootElement.TryGetProperty("detail", out var detail) ? detail.GetString() : body;
		}
		catch (JsonException)
		{
			return body;
		}
	}

	[Test]
	public async Task ObjectPack_Create_SetsServerSideOwner_AndListsInMeEndpoint()
	{
		using var anon = await CreateAndSeedAsync();
		var (owner, ownerId) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;
		var (other, _) = await LoginStubAsync(anon, "test-user-2");
		using var otherClient = other;

		using var create = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("My Object Pack"));
		var packId = await CreatedPackIdAsync(create, "objectpacks");
		var created = await create.Content.ReadFromJsonAsync<DtoItemPackEntry>();
		Assert.That(created!.Id, Is.EqualTo(packId));
		Assert.That(created.Name, Is.EqualTo("My Object Pack"));

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var row = await db.ObjectPacks.SingleAsync(p => p.Id == packId);
			Assert.That(row.OwnerUserId, Is.EqualTo(ownerId));
		}

		var mine = await ownerClient.GetFromJsonAsync<DtoObjectPackListEntry[]>(MeObjectPacksUrl);
		Assert.That(mine!.Select(p => p.Id), Does.Contain(packId));

		var otherMine = await otherClient.GetFromJsonAsync<DtoObjectPackListEntry[]>(MeObjectPacksUrl);
		Assert.That(otherMine!.Select(p => p.Id), Does.Not.Contain(packId));

		// Public list stays anonymous and includes the new pack.
		var publicList = await anon.GetFromJsonAsync<DtoItemPackEntry[]>(ObjectPacksUrl);
		Assert.That(publicList!.Select(p => p.Id), Does.Contain(packId));
	}

	[Test]
	public async Task ScenarioPack_Create_SetsServerSideOwner_AndListsInMeEndpoint()
	{
		using var anon = await CreateAndSeedAsync();
		var (owner, ownerId) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;
		var (other, _) = await LoginStubAsync(anon, "test-user-2");
		using var otherClient = other;

		using var create = await ownerClient.PostAsJsonAsync(ScenarioPacksUrl, ScenarioPackRequest("My Scenario Pack", items: [new DtoScenarioEntry(1, "scenario-one")]));
		var packId = await CreatedPackIdAsync(create, "scenariopacks");

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var row = await db.ScenarioPacks.Include(p => p.Scenarios).SingleAsync(p => p.Id == packId);
			Assert.That(row.OwnerUserId, Is.EqualTo(ownerId));
			Assert.That(row.Scenarios.Select(s => s.Id), Is.EqualTo(new[] { 1UL }));
		}

		var mine = await ownerClient.GetFromJsonAsync<DtoScenarioPackListEntry[]>(MeScenarioPacksUrl);
		Assert.That(mine!.Select(p => p.Id), Does.Contain(packId));

		var otherMine = await otherClient.GetFromJsonAsync<DtoScenarioPackListEntry[]>(MeScenarioPacksUrl);
		Assert.That(otherMine!.Select(p => p.Id), Does.Not.Contain(packId));

		var publicList = await anon.GetFromJsonAsync<DtoItemPackDescriptor<DtoScenarioEntry>[]>(ScenarioPacksUrl);
		Assert.That(publicList!.Select(p => p.Id), Does.Contain(packId));
	}

	[Test]
	public async Task PackEndpoints_RequireAuthentication_ForWritesAndMe()
	{
		using var anon = await CreateAndSeedAsync();

		using (var postObjectPack = await anon.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Anon Pack")))
			Assert.That(postObjectPack.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using (var postScenarioPack = await anon.PostAsJsonAsync(ScenarioPacksUrl, ScenarioPackRequest("Anon Scenario Pack")))
			Assert.That(postScenarioPack.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using (var meObjectPacks = await anon.GetAsync(MeObjectPacksUrl))
			Assert.That(meObjectPacks.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using (var meScenarioPacks = await anon.GetAsync(MeScenarioPacksUrl))
			Assert.That(meScenarioPacks.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		var (owner, _) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;
		using var create = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Seed Pack"));
		var packId = await CreatedPackIdAsync(create, "objectpacks");

		using var anonPut = await anon.PutAsJsonAsync($"{ObjectPacksUrl}/{packId}", ObjectPackUpdate(packId, "Anon Update"));
		Assert.That(anonPut.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using var anonDelete = await anon.DeleteAsync($"{ObjectPacksUrl}/{packId}");
		Assert.That(anonDelete.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		using var createScenario = await ownerClient.PostAsJsonAsync(ScenarioPacksUrl, ScenarioPackRequest("Seed Scenario Pack"));
		var scenarioPackId = await CreatedPackIdAsync(createScenario, "scenariopacks");
		using var anonPutScenario = await anon.PutAsJsonAsync($"{ScenarioPacksUrl}/{scenarioPackId}", ScenarioPackUpdate(scenarioPackId, "Anon Update"));
		Assert.That(anonPutScenario.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using var anonDeleteScenario = await anon.DeleteAsync($"{ScenarioPacksUrl}/{scenarioPackId}");
		Assert.That(anonDeleteScenario.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}

	[Test]
	public async Task ObjectPack_NonOwnerCannotModifyOrDelete_OwnerCan()
	{
		using var anon = await CreateAndSeedAsync();
		var (owner, ownerId) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;
		var (other, _) = await LoginStubAsync(anon, "test-user-2");
		using var otherClient = other;

		using var create = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Owned Pack"));
		var packId = await CreatedPackIdAsync(create, "objectpacks");

		using (var otherPut = await otherClient.PutAsJsonAsync($"{ObjectPacksUrl}/{packId}", ObjectPackUpdate(packId, "Hijacked")))
			Assert.That(otherPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var otherDelete = await otherClient.DeleteAsync($"{ObjectPacksUrl}/{packId}"))
			Assert.That(otherDelete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var row = await db.ObjectPacks.SingleAsync(p => p.Id == packId);
			Assert.That(row.Name, Is.EqualTo("Owned Pack"));
			Assert.That(row.OwnerUserId, Is.EqualTo(ownerId));
		}

		using (var ownerPut = await ownerClient.PutAsJsonAsync($"{ObjectPacksUrl}/{packId}", ObjectPackUpdate(packId, "Renamed Pack")))
		{
			Assert.That(ownerPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ownerPut.Content.ReadAsStringAsync());
			var updated = await ownerPut.Content.ReadFromJsonAsync<DtoObjectPackDescriptor>();
			Assert.That(updated!.Name, Is.EqualTo("Renamed Pack"));
		}

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var row = await db.ObjectPacks.SingleAsync(p => p.Id == packId);
			Assert.That(row.Name, Is.EqualTo("Renamed Pack"));
			Assert.That(row.OwnerUserId, Is.EqualTo(ownerId));
		}

		using (var ownerDelete = await ownerClient.DeleteAsync($"{ObjectPacksUrl}/{packId}"))
			Assert.That(ownerDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		using (var gone = await anon.GetAsync($"{ObjectPacksUrl}/{packId}"))
			Assert.That(gone.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using (var deleteAgain = await ownerClient.DeleteAsync($"{ObjectPacksUrl}/{packId}"))
			Assert.That(deleteAgain.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}

	[Test]
	public async Task ObjectPack_ModeratorWithModifyPermission_AndAdmin_CanModifyOthersPack()
	{
		using var anon = await CreateAndSeedAsync();
		var (owner, _) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;

		using var create1 = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Pack For Moderator"));
		var pack1Id = await CreatedPackIdAsync(create1, "objectpacks");
		using var create2 = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Pack For Admin"));
		var pack2Id = await CreatedPackIdAsync(create2, "objectpacks");

		using var admin = await LoginAdminClientAsync(anon);
		var (moderator, moderatorId) = await RegisterLocalAsync(anon, "packmoderator");
		using var moderatorOldClient = moderator;
		var detail = await ToggleClaimAsync(admin, moderatorId, LocoPermissions.ObjectPacksModify);
		Assert.That(detail.PermissionClaims, Does.Contain(LocoPermissions.ObjectPacksModify));

		// Re-issue the bearer token so it carries the new permission claim.
		var moderatorToken = await LoginLocalAsync(anon, "packmoderator@example.com", DefaultPassword);
		using var moderatorClient = CreateClient(_factory, moderatorToken);

		using (var moderatorPut = await moderatorClient.PutAsJsonAsync($"{ObjectPacksUrl}/{pack1Id}", ObjectPackUpdate(pack1Id, "Moderated Pack")))
			Assert.That(moderatorPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await moderatorPut.Content.ReadAsStringAsync());
		using (var moderatorDelete = await moderatorClient.DeleteAsync($"{ObjectPacksUrl}/{pack1Id}"))
			Assert.That(moderatorDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		using (var adminPut = await admin.PutAsJsonAsync($"{ObjectPacksUrl}/{pack2Id}", ObjectPackUpdate(pack2Id, "Admin Edited Pack")))
			Assert.That(adminPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await adminPut.Content.ReadAsStringAsync());
		using (var adminDelete = await admin.DeleteAsync($"{ObjectPacksUrl}/{pack2Id}"))
			Assert.That(adminDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
	}

	[Test]
	public async Task ObjectPack_AuthorAssignment_OwnerNeedsLinkedAuthor_CuratorCanAssignAny()
	{
		using var anon = await CreateAndSeedAsync();
		using var admin = await LoginAdminClientAsync(anon);
		var (ownerOld, ownerId) = await RegisterLocalAsync(anon, "packowner");
		ownerOld.Dispose();

		var linked = await LinkAuthorAsync(admin, ownerId, authorId: 1);
		Assert.That(linked.LinkedAuthors.Select(a => a.Id), Does.Contain(1UL));

		using var owner = CreateClient(_factory, await LoginLocalAsync(anon, "packowner@example.com", DefaultPassword));

		using (var unlinkedAuthor = await owner.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Bad Author Pack", [new DtoAuthorEntry(2, "Other Author")])))
		{
			Assert.That(unlinkedAuthor.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
			Assert.That(await ProblemDetailAsync(unlinkedAuthor), Is.EqualTo("You can only assign author pseudonyms linked to your own account."));
		}

		ulong packId;
		using (var linkedAuthor = await owner.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Good Author Pack", [new DtoAuthorEntry(1, "Linked Author")])))
		{
			packId = await CreatedPackIdAsync(linkedAuthor, "objectpacks");
		}

		var descriptor = await anon.GetFromJsonAsync<DtoItemPackDescriptor<DtoObjectEntry>>($"{ObjectPacksUrl}/{packId}");
		Assert.That(descriptor!.Authors.Select(a => a.Id), Is.EqualTo(new[] { 1UL }));

		// Even after the link is removed, the existing pack author can be retained by its owner.
		var unlinked = await UnlinkAuthorAsync(admin, ownerId, 1);
		Assert.That(unlinked.LinkedAuthors, Is.Empty);

		using (var retain = await owner.PutAsJsonAsync($"{ObjectPacksUrl}/{packId}", ObjectPackUpdate(packId, "Good Author Pack", [new DtoAuthorEntry(1, "Linked Author")])))
			Assert.That(retain.StatusCode, Is.EqualTo(HttpStatusCode.OK), await retain.Content.ReadAsStringAsync());

		using (var addUnlinked = await owner.PutAsJsonAsync($"{ObjectPacksUrl}/{packId}", ObjectPackUpdate(packId, "Good Author Pack", [new DtoAuthorEntry(2, "Other Author")])))
		{
			Assert.That(addUnlinked.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
			Assert.That(await ProblemDetailAsync(addUnlinked), Is.EqualTo("You can only assign author pseudonyms linked to your own account."));
		}

		// A curator (via Curator role) may assign any author and modify any pack.
		var (curatorOld, curatorId) = await RegisterLocalAsync(anon, "packcurator");
		curatorOld.Dispose();
		var curated = await ToggleRoleAsync(admin, curatorId, "Curator");
		Assert.That(curated.Roles, Does.Contain("Curator"));
		using var curator = CreateClient(_factory, await LoginLocalAsync(anon, "packcurator@example.com", DefaultPassword));

		using (var curatorCreate = await curator.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Curated Pack", [new DtoAuthorEntry(2, "Other Author")])))
			Assert.That(curatorCreate.StatusCode, Is.EqualTo(HttpStatusCode.Created), await curatorCreate.Content.ReadAsStringAsync());

		using (var curatorUpdateOther = await curator.PutAsJsonAsync($"{ObjectPacksUrl}/{packId}", ObjectPackUpdate(packId, "Good Author Pack", [new DtoAuthorEntry(2, "Other Author")])))
			Assert.That(curatorUpdateOther.StatusCode, Is.EqualTo(HttpStatusCode.OK), await curatorUpdateOther.Content.ReadAsStringAsync());

		using (var missingAuthor = await curator.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Missing Author Pack", [new DtoAuthorEntry(999, "Ghost Author")])))
		{
			Assert.That(missingAuthor.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
			Assert.That(await ProblemDetailAsync(missingAuthor), Is.EqualTo("One or more selected authors do not exist."));
		}
	}

	[Test]
	public async Task ScenarioPack_OwnershipAndAuthorRules()
	{
		using var anon = await CreateAndSeedAsync();
		var (owner, _) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;
		var (other, _) = await LoginStubAsync(anon, "test-user-2");
		using var otherClient = other;

		using var create = await ownerClient.PostAsJsonAsync(ScenarioPacksUrl, ScenarioPackRequest("Owned Scenario Pack", items: [new DtoScenarioEntry(1, "scenario-one")]));
		var packId = await CreatedPackIdAsync(create, "scenariopacks");

		using (var otherPut = await otherClient.PutAsJsonAsync($"{ScenarioPacksUrl}/{packId}", ScenarioPackUpdate(packId, "Hijacked")))
			Assert.That(otherPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var otherDelete = await otherClient.DeleteAsync($"{ScenarioPacksUrl}/{packId}"))
			Assert.That(otherDelete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		// Owner cannot attach an author not linked to their account.
		using (var badAuthor = await ownerClient.PutAsJsonAsync($"{ScenarioPacksUrl}/{packId}", ScenarioPackUpdate(packId, "Owned Scenario Pack", [new DtoAuthorEntry(1, "Linked Author")])))
		{
			Assert.That(badAuthor.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
			Assert.That(await ProblemDetailAsync(badAuthor), Is.EqualTo("You can only assign author pseudonyms linked to your own account."));
		}

		using (var ownerPut = await ownerClient.PutAsJsonAsync($"{ScenarioPacksUrl}/{packId}", ScenarioPackUpdate(packId, "Renamed Scenario Pack", scenarios: [new DtoItemRef(1, "scenario-one")])))
		{
			Assert.That(ownerPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ownerPut.Content.ReadAsStringAsync());
			var updated = await ownerPut.Content.ReadFromJsonAsync<DtoScenarioPackDescriptor>();
			Assert.That(updated!.Name, Is.EqualTo("Renamed Scenario Pack"));
			Assert.That(updated.Scenarios.Select(s => s.Id), Is.EqualTo(new[] { 1UL }));
		}

		// Admin satisfies the modify permission and can delete any pack.
		using var admin = await LoginAdminClientAsync(anon);
		using (var adminDelete = await admin.DeleteAsync($"{ScenarioPacksUrl}/{packId}"))
			Assert.That(adminDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
	}

	[Test]
	public async Task Packs_Validation_Errors()
	{
		using var anon = await CreateAndSeedAsync();
		var (owner, _) = await LoginStubAsync(anon, "test-user-1");
		using var ownerClient = owner;

		using (var blankObjectPack = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("   ")))
		{
			Assert.That(blankObjectPack.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
			Assert.That(await ProblemDetailAsync(blankObjectPack), Is.EqualTo("Name required"));
		}

		using (var blankScenarioPack = await ownerClient.PostAsJsonAsync(ScenarioPacksUrl, ScenarioPackRequest("")))
		{
			Assert.That(blankScenarioPack.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
			Assert.That(await ProblemDetailAsync(blankScenarioPack), Is.EqualTo("Name required"));
		}

		using (var first = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Duplicate Pack Name")))
			_ = await CreatedPackIdAsync(first, "objectpacks");
		using (var duplicate = await ownerClient.PostAsJsonAsync(ObjectPacksUrl, ObjectPackRequest("Duplicate Pack Name")))
		{
			Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
			Assert.That(await ProblemDetailAsync(duplicate), Is.EqualTo("A pack with the same name already exists."));
		}

		using (var missingObjectUpdate = await ownerClient.PutAsJsonAsync($"{ObjectPacksUrl}/999", ObjectPackUpdate(999, "Missing")))
			Assert.That(missingObjectUpdate.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using (var missingScenarioUpdate = await ownerClient.PutAsJsonAsync($"{ScenarioPacksUrl}/999", ScenarioPackUpdate(999, "Missing")))
			Assert.That(missingScenarioUpdate.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using (var missingObjectDelete = await ownerClient.DeleteAsync($"{ObjectPacksUrl}/999"))
			Assert.That(missingObjectDelete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using (var missingScenarioDelete = await ownerClient.DeleteAsync($"{ScenarioPacksUrl}/999"))
			Assert.That(missingScenarioDelete.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}
}
