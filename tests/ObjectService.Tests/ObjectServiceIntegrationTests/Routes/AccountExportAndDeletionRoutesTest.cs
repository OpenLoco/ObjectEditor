using Common;
using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService;
using ObjectService.Identity.ExternalAuth;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class AccountExportAndDeletionRoutesTest
{
	const string ExportUrl = "/v2/identity/manage/export";
	const string DeleteAccountUrl = "/v2/identity/manage/account";

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	async Task<DtoCurrentUser> GetMeAsync(HttpClient client)
	{
		using var response = await client.GetAsync(ManageMeUrl);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoCurrentUser>())!;
	}

	static DtoItemPackDescriptor<DtoObjectEntry> ObjectPackRequest(string name) =>
		new(0, name, "desc", null, null, DateOnly.UtcToday, [], [], [], null);

	static DtoItemPackDescriptor<DtoScenarioEntry> ScenarioPackRequest(string name, ICollection<DtoScenarioEntry> items) =>
		new(0, name, "desc", null, null, DateOnly.UtcToday, items, [], [], null);

	static async Task<ulong> CreatedPackIdAsync(HttpResponseMessage response, string baseRoute)
	{
		var body = await response.Content.ReadAsStringAsync();
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), body);
		var location = response.Headers.Location!;
		var path = location.IsAbsoluteUri ? location.AbsolutePath : location.OriginalString;
		Assert.That(path, Does.StartWith($"/v2/{baseRoute}/"), body);
		return ulong.Parse(path[(path.LastIndexOf('/') + 1)..]);
	}

	[Test]
	public async Task Export_ReturnsMinimalAccountData_WithNoStoreAndNoSecrets()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			db.Authors.Add(new TblAuthor { Id = 1, Name = "Linked Author" });
			db.Objects.Add(new TblObject
			{
				Id = 1,
				Name = "liked-object",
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
		}

		var token = await RegisterAndLoginLocalAsync(anon, "exportuser");
		using var user = CreateClient(_factory, token);
		var me = await GetMeAsync(user);

		// Link an author pseudonym (admin-managed).
		using (var linkAuthor = await admin.PostAsync($"/v2/users/{me.Id}/authors/1", null))
			Assert.That(linkAuthor.StatusCode, Is.EqualTo(HttpStatusCode.OK), await linkAuthor.Content.ReadAsStringAsync());

		// Link a second login provider.
		using (var linkStart = await user.PostAsync(LinkUrl, content: null))
		{
			var challenge = (await linkStart.Content.ReadFromJsonAsync<DtoExternalLinkChallenge>())!;
			using var callback = await CompleteAuthorizeAsync(user, challenge.ChallengeUrl, "test-user-1");
			Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
			Assert.That(GetQueryValue(callback.Headers.Location!, ExternalAuthConstants.LinkedQueryKey), Is.EqualTo(ExternalAuthConstants.LoginProviderTest));
		}

		// Like an object.
		using (var like = await user.PutAsync("/v2/objects/1/like", null))
			Assert.That(like.StatusCode, Is.EqualTo(HttpStatusCode.OK), await like.Content.ReadAsStringAsync());

		// Create an object pack and a scenario pack owned by the user.
		ulong objectPackId;
		ulong scenarioPackId;
		using (var createObjectPack = await user.PostAsJsonAsync("/v2/objectpacks", ObjectPackRequest("My Export Object Pack")))
			objectPackId = await CreatedPackIdAsync(createObjectPack, "objectpacks");
		using (var createScenarioPack = await user.PostAsJsonAsync("/v2/scenariopacks", ScenarioPackRequest("My Export Scenario Pack", [new DtoScenarioEntry(1, "scenario-one")])))
			scenarioPackId = await CreatedPackIdAsync(createScenarioPack, "scenariopacks");

		// Grant a role and a permission claim.
		using (var role = await admin.PostAsJsonAsync($"/v2/users/{me.Id}/roles", new DtoUserRoleRequest("Curator")))
			Assert.That(role.StatusCode, Is.EqualTo(HttpStatusCode.OK), await role.Content.ReadAsStringAsync());
		using (var claim = await admin.PostAsJsonAsync($"/v2/users/{me.Id}/claims", new DtoUserClaimRequest(LocoPermissions.TagsManage)))
			Assert.That(claim.StatusCode, Is.EqualTo(HttpStatusCode.OK), await claim.Content.ReadAsStringAsync());

		// Anonymous export is rejected.
		using (var anonExport = await anon.GetAsync(ExportUrl))
			Assert.That(anonExport.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		using var response = await user.GetAsync(ExportUrl);
		var rawBody = await response.Content.ReadAsStringAsync();
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), rawBody);
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
		Assert.That(response.Content.Headers.ContentDisposition?.FileName, Does.Contain($"openloco-account-export-{DateTime.UtcNow:yyyyMMdd}.json"));

		// The export must never include credentials or tokens.
		foreach (var forbidden in new[] { "PasswordHash", "SecurityStamp", "accessToken", "refreshToken", "Password" })
		{
			Assert.That(rawBody.ToLowerInvariant(), Does.Not.Contain(forbidden.ToLowerInvariant()), $"export leaked {forbidden}");
		}

		using var doc = JsonDocument.Parse(rawBody);
		var root = doc.RootElement;
		var profile = root.GetProperty("profile");
		Assert.That(profile.GetProperty("id").GetUInt64(), Is.EqualTo(me.Id));
		Assert.That(profile.GetProperty("userName").GetString(), Is.EqualTo("exportuser"));
		Assert.That(profile.GetProperty("email").GetString(), Is.EqualTo("exportuser@example.com"));

		Assert.That(root.GetProperty("linkedProviders").EnumerateArray().Select(e => e.GetString()).ToArray(), Does.Contain("Test Provider (Development)"));

		var linkedAuthors = root.GetProperty("linkedAuthors").EnumerateArray().ToArray();
		Assert.That(linkedAuthors.Length, Is.EqualTo(1));
		Assert.That(linkedAuthors[0].GetProperty("id").GetUInt64(), Is.EqualTo(1UL));
		Assert.That(linkedAuthors[0].GetProperty("name").GetString(), Is.EqualTo("Linked Author"));

		var likes = root.GetProperty("likes").EnumerateArray().ToArray();
		Assert.That(likes.Length, Is.EqualTo(1));
		Assert.That(likes[0].GetProperty("objectId").GetUInt64(), Is.EqualTo(1UL));
		Assert.That(likes[0].GetProperty("name").GetString(), Is.EqualTo("liked-object"));

		var objectPacks = root.GetProperty("objectPacks").EnumerateArray().ToArray();
		Assert.That(objectPacks.Length, Is.EqualTo(1));
		Assert.That(objectPacks[0].GetProperty("id").GetUInt64(), Is.EqualTo(objectPackId));
		Assert.That(objectPacks[0].GetProperty("name").GetString(), Is.EqualTo("My Export Object Pack"));

		var scenarioPacks = root.GetProperty("scenarioPacks").EnumerateArray().ToArray();
		Assert.That(scenarioPacks.Length, Is.EqualTo(1));
		Assert.That(scenarioPacks[0].GetProperty("id").GetUInt64(), Is.EqualTo(scenarioPackId));
		Assert.That(scenarioPacks[0].GetProperty("name").GetString(), Is.EqualTo("My Export Scenario Pack"));

		Assert.That(root.GetProperty("roles").EnumerateArray().Select(e => e.GetString()).ToArray(), Does.Contain("Curator"));
		Assert.That(root.GetProperty("permissions").EnumerateArray().Select(e => e.GetString()).ToArray(), Does.Contain(LocoPermissions.TagsManage));
		Assert.That(root.GetProperty("exportedAtUtc").GetDateTimeOffset(), Is.LessThanOrEqualTo(DateTimeOffset.UtcNow.AddMinutes(1)));
	}

	[Test]
	public async Task DeleteAccount_ErasesIdentityAndOwnedPacks_ButRetainsUploadedObjectsAndClearsOwnership()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			db.Authors.Add(new TblAuthor { Id = 1, Name = "Linked Author" });
			db.Objects.Add(new TblObject
			{
				Id = 1,
				Name = "liked-object",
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
		}

		var token = await RegisterAndLoginLocalAsync(anon, "deleteuser");
		using var user = CreateClient(_factory, token);
		var me = await GetMeAsync(user);

		using (var linkAuthor = await admin.PostAsync($"/v2/users/{me.Id}/authors/1", null))
			Assert.That(linkAuthor.StatusCode, Is.EqualTo(HttpStatusCode.OK), await linkAuthor.Content.ReadAsStringAsync());

		using (var linkStart = await user.PostAsync(LinkUrl, content: null))
		{
			var challenge = (await linkStart.Content.ReadFromJsonAsync<DtoExternalLinkChallenge>())!;
			using var callback = await CompleteAuthorizeAsync(user, challenge.ChallengeUrl, "test-user-2");
			Assert.That(GetQueryValue(callback.Headers.Location!, ExternalAuthConstants.LinkedQueryKey), Is.EqualTo(ExternalAuthConstants.LoginProviderTest));
		}

		using (var like = await user.PutAsync("/v2/objects/1/like", null))
			Assert.That(like.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		ulong objectPackId;
		ulong scenarioPackId;
		using (var createObjectPack = await user.PostAsJsonAsync("/v2/objectpacks", ObjectPackRequest("Pack To Delete")))
			objectPackId = await CreatedPackIdAsync(createObjectPack, "objectpacks");
		using (var createScenarioPack = await user.PostAsJsonAsync("/v2/scenariopacks", ScenarioPackRequest("Scenario Pack To Delete", [new DtoScenarioEntry(1, "scenario-one")])))
			scenarioPackId = await CreatedPackIdAsync(createScenarioPack, "scenariopacks");

		using (var role = await admin.PostAsJsonAsync($"/v2/users/{me.Id}/roles", new DtoUserRoleRequest("Curator")))
			Assert.That(role.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		// Seed a user-uploaded object (retained after deletion, ownership cleared) and a handoff code.
		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			db.Objects.Add(new TblObject
			{
				Id = 900,
				Name = "owned-upload",
				ObjectType = ObjectType.Vehicle,
				ObjectSource = ObjectSource.Custom,
				Availability = ObjectAvailability.Available,
				OwnerUserId = me.Id,
				Authors = [await db.Authors.SingleAsync(a => a.Id == 1)],
			});
			db.IdentityHandoffCodes.Add(new TblIdentityHandoffCode
			{
				CodeHash = "seeded-handoff-code-hash",
				UserId = me.Id,
				Purpose = "login",
				ClientId = ExternalAuthIntegrationFactory.BffClientId,
				CallbackUri = ExternalAuthIntegrationFactory.BffCallbackUri,
				CreatedAtUtc = DateTime.UtcNow,
				ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5),
			});
			await db.SaveChangesAsync();
		}

		// Anonymous deletion is rejected.
		using (var anonDelete = await anon.DeleteAsync(DeleteAccountUrl))
			Assert.That(anonDelete.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		using (var delete = await user.DeleteAsync(DeleteAccountUrl))
		{
			Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK), await delete.Content.ReadAsStringAsync());
			Assert.That(await delete.Content.ReadFromJsonAsync<bool>(), Is.True);
		}

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();

			// Identity rows, logins, tokens, claims, roles, links, likes and handoff codes are gone.
			Assert.That(await db.Users.AnyAsync(u => u.Id == me.Id), Is.False);
			Assert.That(await db.UserLogins.AnyAsync(l => l.UserId == me.Id), Is.False);
			Assert.That(await db.UserTokens.AnyAsync(t => t.UserId == me.Id), Is.False);
			Assert.That(await db.UserClaims.AnyAsync(c => c.UserId == me.Id), Is.False);
			Assert.That(await db.UserRoles.AnyAsync(r => r.UserId == me.Id), Is.False);
			Assert.That(await db.UserAuthors.AnyAsync(ua => ua.UserId == me.Id), Is.False);
			Assert.That(await db.UserObjectLikes.AnyAsync(l => l.UserId == me.Id), Is.False);
			Assert.That(await db.IdentityHandoffCodes.AnyAsync(h => h.UserId == me.Id), Is.False);

			// User-created packs are deleted.
			Assert.That(await db.ObjectPacks.AnyAsync(p => p.Id == objectPackId), Is.False);
			Assert.That(await db.ScenarioPacks.AnyAsync(p => p.Id == scenarioPackId), Is.False);

			// Uploaded objects and author pseudonyms are retained; only ownership is cleared.
			var retained = await db.Objects.Include(o => o.Authors).SingleOrDefaultAsync(o => o.Id == 900);
			Assert.That(retained, Is.Not.Null);
			Assert.That(retained!.OwnerUserId, Is.Null);
			Assert.That(retained.Authors.Select(a => a.Id), Is.EqualTo(new[] { 1UL }));
			Assert.That(await db.Authors.AnyAsync(a => a.Id == 1), Is.True);
		}

		// The deleted account can no longer sign in.
		using (var loginAfterDelete = await anon.PostAsJsonAsync(Prefix + Definitions.Web.Routes.IdentityLogin + "?useCookies=false", new DtoLoginRequest("deleteuser@example.com", DefaultPassword)))
			Assert.That(loginAfterDelete.IsSuccessStatusCode, Is.False);

		// The old bearer token is no longer accepted.
		using (var meAfterDelete = await user.GetAsync(ManageMeUrl))
			Assert.That(meAfterDelete.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}
}
