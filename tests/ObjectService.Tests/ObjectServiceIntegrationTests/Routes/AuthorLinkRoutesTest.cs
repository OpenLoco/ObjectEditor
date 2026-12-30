using Common;
using UniqueObjectId = System.UInt64;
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
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class AuthorLinkRoutesTest
{
	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	async Task SeedAuthorsAsync()
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		db.Authors.AddRange(
			new TblAuthor { Id = 1, Name = "Author One" },
			new TblAuthor { Id = 2, Name = "Author Two" });
		await db.SaveChangesAsync();
	}

	static async Task<DtoCurrentUser> GetMeAsync(HttpClient client)
	{
		using var response = await client.GetAsync(ManageMeUrl);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoCurrentUser>())!;
	}

	static DtoObjectPostResponse ObjectPutRequest(UniqueObjectId id, string name, ICollection<DtoAuthorEntry>? authors = null) =>
		new(
			Id: id,
			Name: name,
			DisplayName: name,
			DatChecksum: null,
			Description: null,
			ObjectSource: ObjectSource.Custom,
			ObjectType: ObjectType.Vehicle,
			VehicleType: null,
			Availability: ObjectAvailability.Available,
			CreatedDate: null,
			ModifiedDate: null,
			UploadedDate: DateOnly.UtcToday,
			Licence: null,
			Authors: authors ?? [],
			Tags: [],
			ObjectPacks: [],
			DatObjects: [],
			StringTable: new DtoStringTableDescriptor([], id),
			SubObject: null);

	[Test]
	public async Task Admin_CanLinkAndUnlinkAuthors_AndDetailListsThem()
	{
		using var anon = CreateClient(_factory);
		await SeedAuthorsAsync();

		var token = await RegisterAndLoginLocalAsync(anon, "authoruser");
		using var user = CreateClient(_factory, token);
		var me = await GetMeAsync(user);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		// Self-service author claiming is forbidden; anonymous is rejected outright.
		using (var anonLink = await anon.PostAsync($"/v2/users/{me.Id}/authors/1", null))
			Assert.That(anonLink.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using (var selfLink = await user.PostAsync($"/v2/users/{me.Id}/authors/1", null))
			Assert.That(selfLink.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		using (var link = await admin.PostAsync($"/v2/users/{me.Id}/authors/1", null))
		{
			Assert.That(link.StatusCode, Is.EqualTo(HttpStatusCode.OK), await link.Content.ReadAsStringAsync());
			var detail = (await link.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
			Assert.That(detail.LinkedAuthors.Select(a => (a.Id, a.Name)), Is.EqualTo(new[] { (1UL, "Author One") }));
		}

		// Linking the same author again is idempotent.
		using (var relink = await admin.PostAsync($"/v2/users/{me.Id}/authors/1", null))
		{
			Assert.That(relink.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var detail = (await relink.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
			Assert.That(detail.LinkedAuthors, Has.Count.EqualTo(1));
		}

		// Unknown author is 404.
		using (var unknownAuthor = await admin.PostAsync($"/v2/users/{me.Id}/authors/999", null))
			Assert.That(unknownAuthor.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

		// The detail route is admin-only.
		using (var anonDetail = await anon.GetAsync($"/v2/users/{me.Id}/detail"))
			Assert.That(anonDetail.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using (var userDetail = await user.GetAsync($"/v2/users/{me.Id}/detail"))
			Assert.That(userDetail.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var adminDetail = await admin.GetAsync($"/v2/users/{me.Id}/detail"))
		{
			Assert.That(adminDetail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var detail = (await adminDetail.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
			Assert.That(detail.LinkedAuthors.Select(a => a.Id), Is.EqualTo(new[] { 1UL }));
		}

		// Any authenticated user may read the user list/detail and role list.
		var users = await user.GetFromJsonAsync<DtoUserListEntry[]>("/v2/users");
		Assert.That(users!.Select(u => u.Id), Does.Contain(me.Id));
		var entry = await user.GetFromJsonAsync<DtoUserEntry>($"/v2/users/{me.Id}");
		Assert.That(entry!.UserName, Is.EqualTo("authoruser"));
		using (var roles = await user.GetAsync("/v2/roles"))
			Assert.That(roles.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		// Unlink: anon 401, self 403, admin 200 and the list empties; unlink is idempotent.
		using (var anonUnlink = await anon.DeleteAsync($"/v2/users/{me.Id}/authors/1"))
			Assert.That(anonUnlink.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using (var selfUnlink = await user.DeleteAsync($"/v2/users/{me.Id}/authors/1"))
			Assert.That(selfUnlink.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var unlink = await admin.DeleteAsync($"/v2/users/{me.Id}/authors/1"))
		{
			Assert.That(unlink.StatusCode, Is.EqualTo(HttpStatusCode.OK), await unlink.Content.ReadAsStringAsync());
			var detail = (await unlink.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
			Assert.That(detail.LinkedAuthors, Is.Empty);
		}

		using (var unlinkAgain = await admin.DeleteAsync($"/v2/users/{me.Id}/authors/1"))
			Assert.That(unlinkAgain.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		// Unknown user is 404 on both link and unlink.
		using (var missingUserLink = await admin.PostAsync("/v2/users/999999/authors/1", null))
			Assert.That(missingUserLink.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using (var missingUserUnlink = await admin.DeleteAsync("/v2/users/999999/authors/1"))
			Assert.That(missingUserUnlink.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}

	[Test]
	public async Task CuratorWithAuthorManagePermission_CanLinkAuthors_ButOtherUsersCannot()
	{
		using var anon = CreateClient(_factory);
		await SeedAuthorsAsync();

		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));
		var targetToken = await RegisterAndLoginLocalAsync(anon, "targetuser");
		using var target = CreateClient(_factory, targetToken);
		var targetMe = await GetMeAsync(target);

		var curatorToken = await RegisterAndLoginLocalAsync(anon, "authorcurator");
		using var curatorOld = CreateClient(_factory, curatorToken);
		var curatorMe = await GetMeAsync(curatorOld);

		using (var toggle = await admin.PostAsJsonAsync($"/v2/users/{curatorMe.Id}/claims", new DtoUserClaimRequest(LocoPermissions.AuthorManage)))
			Assert.That(toggle.StatusCode, Is.EqualTo(HttpStatusCode.OK), await toggle.Content.ReadAsStringAsync());

		// Re-issue the token so it carries the new permission claim.
		using var curator = CreateClient(_factory, await LoginLocalAsync(anon, "authorcurator@example.com", DefaultPassword));

		using (var curatorLink = await curator.PostAsync($"/v2/users/{targetMe.Id}/authors/2", null))
		{
			Assert.That(curatorLink.StatusCode, Is.EqualTo(HttpStatusCode.OK), await curatorLink.Content.ReadAsStringAsync());
			var detail = (await curatorLink.Content.ReadFromJsonAsync<DtoUserDetailDescriptor>())!;
			Assert.That(detail.LinkedAuthors.Select(a => a.Id), Is.EqualTo(new[] { 2UL }));
		}

		using (var curatorUnlink = await curator.DeleteAsync($"/v2/users/{targetMe.Id}/authors/2"))
			Assert.That(curatorUnlink.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		// A plain authenticated user has neither Admin nor author:manage.
		using (var plainLink = await target.PostAsync($"/v2/users/{targetMe.Id}/authors/1", null))
			Assert.That(plainLink.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var plainDetail = await target.GetAsync($"/v2/users/{targetMe.Id}/detail"))
			Assert.That(plainDetail.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
	}

	[Test]
	public async Task LinkedAuthor_GrantsObjectEditPermission_ForNonVanillaObjectsOnly()
	{
		using var anon = CreateClient(_factory);
		await SeedAuthorsAsync();

		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));
		var adminMe = await GetMeAsync(admin);

		var editorToken = await RegisterAndLoginLocalAsync(anon, "objeditor");
		using var editorOld = CreateClient(_factory, editorToken);
		var editorMe = await GetMeAsync(editorOld);
		using var editor = CreateClient(_factory, await LoginLocalAsync(anon, "objeditor@example.com", DefaultPassword));

		var otherToken = await RegisterAndLoginLocalAsync(anon, "otheruser");
		using var other = CreateClient(_factory, otherToken);

		using (var link = await admin.PostAsync($"/v2/users/{editorMe.Id}/authors/1", null))
			Assert.That(link.StatusCode, Is.EqualTo(HttpStatusCode.OK), await link.Content.ReadAsStringAsync());

		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			var author1 = await db.Authors.SingleAsync(a => a.Id == 1);
			db.Objects.AddRange(
				new TblObject
				{
					Id = 1,
					Name = "obj-authored-by-admin",
					ObjectType = ObjectType.Vehicle,
					ObjectSource = ObjectSource.Custom,
					Availability = ObjectAvailability.Available,
					OwnerUserId = adminMe.Id,
					Authors = [author1],
				},
				new TblObject
				{
					Id = 2,
					Name = "obj-owned-by-admin-no-author",
					ObjectType = ObjectType.Vehicle,
					ObjectSource = ObjectSource.Custom,
					Availability = ObjectAvailability.Available,
					OwnerUserId = adminMe.Id,
				},
				new TblObject
				{
					Id = 3,
					Name = "obj-owned-by-editor",
					ObjectType = ObjectType.Vehicle,
					ObjectSource = ObjectSource.Custom,
					Availability = ObjectAvailability.Available,
					OwnerUserId = editorMe.Id,
				},
				new TblObject
				{
					Id = 4,
					Name = "vanilla-object",
					ObjectType = ObjectType.Vehicle,
					ObjectSource = ObjectSource.LocomotionSteam,
					Availability = ObjectAvailability.Unavailable,
					Authors = [author1],
				});
			await db.SaveChangesAsync();
		}

		// Linked author gives edit rights over a custom object owned by someone else.
		using (var editorPut = await editor.PutAsJsonAsync("/v2/objects/1", ObjectPutRequest(1, "obj-authored-by-admin", [new DtoAuthorEntry(1, "Author One")])))
			Assert.That(editorPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await editorPut.Content.ReadAsStringAsync());

		// An unrelated user cannot edit it.
		using (var otherPut = await other.PutAsJsonAsync("/v2/objects/1", ObjectPutRequest(1, "hijacked")))
			Assert.That(otherPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var otherDelete = await other.DeleteAsync("/v2/objects/1"))
			Assert.That(otherDelete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		// A linked author does not grant edit rights over an object with no author link.
		using (var editorUnrelatedPut = await editor.PutAsJsonAsync("/v2/objects/2", ObjectPutRequest(2, "obj-owned-by-admin-no-author")))
			Assert.That(editorUnrelatedPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		// Ownership grants edit rights to the owner.
		using (var ownerPut = await editor.PutAsJsonAsync("/v2/objects/3", ObjectPutRequest(3, "obj-owned-by-editor")))
			Assert.That(ownerPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ownerPut.Content.ReadAsStringAsync());

		// Admin/curator can edit any custom object regardless of ownership or author.
		using (var adminPut = await admin.PutAsJsonAsync("/v2/objects/1", ObjectPutRequest(1, "obj-authored-by-admin", [new DtoAuthorEntry(1, "Author One")])))
			Assert.That(adminPut.StatusCode, Is.EqualTo(HttpStatusCode.OK), await adminPut.Content.ReadAsStringAsync());

		// Vanilla objects remain protected from everyone, including admins and linked authors.
		using (var vanillaAdminPut = await admin.PutAsJsonAsync("/v2/objects/4", ObjectPutRequest(4, "vanilla-object")))
			Assert.That(vanillaAdminPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var vanillaAdminDelete = await admin.DeleteAsync("/v2/objects/4"))
			Assert.That(vanillaAdminDelete.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		using (var vanillaEditorPut = await editor.PutAsJsonAsync("/v2/objects/4", ObjectPutRequest(4, "vanilla-object")))
			Assert.That(vanillaEditorPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		// Removing the author link revokes the delegated edit permission.
		using (var unlink = await admin.DeleteAsync($"/v2/users/{editorMe.Id}/authors/1"))
			Assert.That(unlink.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		using (var revokedPut = await editor.PutAsJsonAsync("/v2/objects/1", ObjectPutRequest(1, "obj-authored-by-admin")))
			Assert.That(revokedPut.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
	}
}
