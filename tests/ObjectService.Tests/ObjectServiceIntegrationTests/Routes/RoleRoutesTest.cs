using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;
using WebRoutes = Definitions.Web.Routes;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class RoleRoutesTest
{
	const string RolesUrl = "/v2/roles";

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	static async Task<HttpClient> AdminClientAsync(ExternalAuthIntegrationFactory factory)
	{
		using var anon = CreateClient(factory);
		return CreateClient(factory, await LoginAdminAsync(anon));
	}

	static async Task<DtoRoleDetailDescriptor> CreateRoleAsync(HttpClient admin, string name)
	{
		using var response = await admin.PostAsJsonAsync(RolesUrl, new DtoRoleCreateRequest(name));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created), await response.Content.ReadAsStringAsync());
		return (await response.Content.ReadFromJsonAsync<DtoRoleDetailDescriptor>())!;
	}

	[Test]
	public async Task RoleMutations_RequireAdmin_AndRoleReadsRequireAuthentication()
	{
		using var anon = CreateClient(_factory);
		using var admin = await AdminClientAsync(_factory);
		using var user = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "roleuser"));
		var roles = await admin.GetFromJsonAsync<DtoRoleEntry[]>(RolesUrl);
		var adminRole = roles!.Single(r => r.Name == "Admin");

		foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
		{
			(HttpMethod.Post, RolesUrl, new DtoRoleCreateRequest("Nope")),
			(HttpMethod.Put, $"{RolesUrl}/{adminRole.Id}", new DtoRoleUpdateRequest("Renamed")),
			(HttpMethod.Delete, $"{RolesUrl}/{adminRole.Id}", null),
			(HttpMethod.Get, $"{RolesUrl}/{adminRole.Id}{WebRoutes.Detail}", null),
			(HttpMethod.Post, $"{RolesUrl}/{adminRole.Id}{WebRoutes.ClaimsSubRoute}", new DtoRoleClaimRequest(LocoPermissions.TagsManage)),
		})
		{
			using var anonRequest = new HttpRequestMessage(method, url)
			{
				Content = body is null ? null : JsonContent.Create(body, body.GetType()),
			};
			using var anonResponse = await anon.SendAsync(anonRequest);
			Assert.That(anonResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), $"anonymous {method} {url}");

			using var userRequest = new HttpRequestMessage(method, url)
			{
				Content = body is null ? null : JsonContent.Create(body, body.GetType()),
			};
			using var userResponse = await user.SendAsync(userRequest);
			Assert.That(userResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), $"regular user {method} {url}");
		}

		using var userList = await user.GetAsync(RolesUrl);
		Assert.That(userList.StatusCode, Is.EqualTo(HttpStatusCode.OK), "authenticated users need the role list for the user editor");
	}

	[Test]
	public async Task Admin_CanCreateRenameAndDeleteRole()
	{
		using var admin = await AdminClientAsync(_factory);

		var created = await CreateRoleAsync(admin, "  Moderator  ");
		using (Assert.EnterMultipleScope())
		{
			Assert.That(created.Name, Is.EqualTo("Moderator"));
			Assert.That(created.IsProtected, Is.False);
			Assert.That(created.PermissionClaims, Is.Empty);
			Assert.That(created.UserCount, Is.EqualTo(0));
		}

		using (var duplicate = await admin.PostAsJsonAsync(RolesUrl, new DtoRoleCreateRequest("Moderator")))
		{
			Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
		}

		using (var empty = await admin.PostAsJsonAsync(RolesUrl, new DtoRoleCreateRequest("   ")))
		{
			Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		using var rename = await admin.PutAsJsonAsync($"{RolesUrl}/{created.Id}", new DtoRoleUpdateRequest("Mods"));
		Assert.That(rename.StatusCode, Is.EqualTo(HttpStatusCode.OK), await rename.Content.ReadAsStringAsync());
		var renamed = await rename.Content.ReadFromJsonAsync<DtoRoleDetailDescriptor>();
		Assert.That(renamed!.Name, Is.EqualTo("Mods"));

		var listed = await admin.GetFromJsonAsync<DtoRoleEntry[]>(RolesUrl);
		Assert.That(listed!.Any(r => r.Id == created.Id && r.Name == "Mods"), Is.True);

		using (var delete = await admin.DeleteAsync($"{RolesUrl}/{created.Id}"))
		{
			Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		}

		using (var gone = await admin.GetAsync($"{RolesUrl}/{created.Id}{WebRoutes.Detail}"))
		{
			Assert.That(gone.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		}
	}

	[Test]
	public async Task BuiltInAdminRole_IsProtectedFromRenameDeleteAndClaims()
	{
		using var admin = await AdminClientAsync(_factory);
		var roles = await admin.GetFromJsonAsync<DtoRoleEntry[]>(RolesUrl);
		var adminRole = roles!.Single(r => r.Name == "Admin");

		var detail = await admin.GetFromJsonAsync<DtoRoleDetailDescriptor>($"{RolesUrl}/{adminRole.Id}{WebRoutes.Detail}");
		Assert.That(detail!.IsProtected, Is.True);

		using (var rename = await admin.PutAsJsonAsync($"{RolesUrl}/{adminRole.Id}", new DtoRoleUpdateRequest("SuperAdmin")))
		{
			Assert.That(rename.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		using (var delete = await admin.DeleteAsync($"{RolesUrl}/{adminRole.Id}"))
		{
			Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		using (var claim = await admin.PostAsJsonAsync($"{RolesUrl}/{adminRole.Id}{WebRoutes.ClaimsSubRoute}", new DtoRoleClaimRequest(LocoPermissions.TagsManage)))
		{
			Assert.That(claim.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}
	}

	[Test]
	public async Task RoleInUse_CannotBeDeleted_UntilMembersRemoved()
	{
		using var anon = CreateClient(_factory);
		using var admin = await AdminClientAsync(_factory);
		var created = await CreateRoleAsync(admin, "InUseRole");
		using var user = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "inuser"));
		var me = await user.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);

		using (var assign = await admin.PostAsJsonAsync($"/v2/users/{me!.Id}/roles", new DtoUserRoleRequest("InUseRole")))
		{
			Assert.That(assign.StatusCode, Is.EqualTo(HttpStatusCode.OK), await assign.Content.ReadAsStringAsync());
		}

		using (var blocked = await admin.DeleteAsync($"{RolesUrl}/{created.Id}"))
		{
			Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), await blocked.Content.ReadAsStringAsync());
		}

		using (var remove = await admin.PostAsJsonAsync($"/v2/users/{me.Id}/roles", new DtoUserRoleRequest("InUseRole")))
		{
			Assert.That(remove.StatusCode, Is.EqualTo(HttpStatusCode.OK), await remove.Content.ReadAsStringAsync());
		}

		using var delete = await admin.DeleteAsync($"{RolesUrl}/{created.Id}");
		Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
	}

	[Test]
	public async Task RoleClaims_ToggleValidateAndAreIncludedInCurrentUserPermissions()
	{
		using var anon = CreateClient(_factory);
		using var admin = await AdminClientAsync(_factory);
		var role = await CreateRoleAsync(admin, "AuthorManagers");

		using (var grant = await admin.PostAsJsonAsync($"{RolesUrl}/{role.Id}{WebRoutes.ClaimsSubRoute}", new DtoRoleClaimRequest(LocoPermissions.AuthorManage)))
		{
			Assert.That(grant.StatusCode, Is.EqualTo(HttpStatusCode.OK), await grant.Content.ReadAsStringAsync());
			var detail = await grant.Content.ReadFromJsonAsync<DtoRoleDetailDescriptor>();
			Assert.That(detail!.PermissionClaims, Does.Contain(LocoPermissions.AuthorManage));
		}

		using (var unknown = await admin.PostAsJsonAsync($"{RolesUrl}/{role.Id}{WebRoutes.ClaimsSubRoute}", new DtoRoleClaimRequest("not:a:permission")))
		{
			Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		// Assign the role to a user and verify the role's permission is reflected for the BFF/current-user data.
		using var userClient = CreateClient(_factory);
		var email = "roled@example.com";
		using (var register = await userClient.PostAsJsonAsync("/v2/identity/register", new DtoRegisterRequest(email, "roleduser", DefaultPassword)))
		{
			Assert.That(register.IsSuccessStatusCode, Is.True, await register.Content.ReadAsStringAsync());
		}

		var userToken = await LoginLocalAsync(userClient, email, DefaultPassword);
		using var user = CreateClient(_factory, userToken);
		var me = await user.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);
		using (var assign = await admin.PostAsJsonAsync($"/v2/users/{me!.Id}/roles", new DtoUserRoleRequest("AuthorManagers")))
		{
			Assert.That(assign.StatusCode, Is.EqualTo(HttpStatusCode.OK), await assign.Content.ReadAsStringAsync());
		}

		// Re-login so the bearer principal reflects the newly assigned role claim.
		var refreshedToken = await LoginLocalAsync(userClient, email, DefaultPassword);
		using var refreshedUser = CreateClient(_factory, refreshedToken);
		var refreshedMe = await refreshedUser.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);
		Assert.That(refreshedMe!.Permissions, Does.Contain(LocoPermissions.AuthorManage), "role-level permission claims must be included in current-user permissions");

		using (var revoke = await admin.PostAsJsonAsync($"{RolesUrl}/{role.Id}{WebRoutes.ClaimsSubRoute}", new DtoRoleClaimRequest(LocoPermissions.AuthorManage)))
		{
			var detail = await revoke.Content.ReadFromJsonAsync<DtoRoleDetailDescriptor>();
			Assert.That(detail!.PermissionClaims, Does.Not.Contain(LocoPermissions.AuthorManage));
		}
	}

	[Test]
	public async Task UserRoleAndAccountSafeguards_PreventSelfAndLastAdminLockout()
	{
		using var anon = CreateClient(_factory);
		using var admin = await AdminClientAsync(_factory);
		var adminMe = await admin.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);
		var adminId = adminMe!.Id;

		// Cannot remove own Admin role, delete self, or lock self.
		using (var removeSelfAdmin = await admin.PostAsJsonAsync($"/v2/users/{adminId}/roles", new DtoUserRoleRequest("Admin")))
		{
			Assert.That(removeSelfAdmin.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await removeSelfAdmin.Content.ReadAsStringAsync());
		}

		using (var deleteSelf = await admin.DeleteAsync($"/v2/users/{adminId}"))
		{
			Assert.That(deleteSelf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await deleteSelf.Content.ReadAsStringAsync());
		}

		using (var lockSelf = await admin.PostAsync($"/v2/users/{adminId}/lockout", null))
		{
			Assert.That(lockSelf.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), await lockSelf.Content.ReadAsStringAsync());
		}

		// Unknown role and unknown permission are rejected.
		using var secondUser = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "secondadmin"));
		var secondMe = await secondUser.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);
		using (var missingRole = await admin.PostAsJsonAsync($"/v2/users/{secondMe!.Id}/roles", new DtoUserRoleRequest("NoSuchRole")))
		{
			Assert.That(missingRole.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		}

		using (var badClaim = await admin.PostAsJsonAsync($"/v2/users/{secondMe.Id}/claims", new DtoUserClaimRequest("bogus:claim")))
		{
			Assert.That(badClaim.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		// Promote the second user to Admin; they can delete the original admin (not the last admin),
		// but deleting/removing their own Admin role remains blocked.
		using (var promote = await admin.PostAsJsonAsync($"/v2/users/{secondMe.Id}/roles", new DtoUserRoleRequest("Admin")))
		{
			Assert.That(promote.StatusCode, Is.EqualTo(HttpStatusCode.OK), await promote.Content.ReadAsStringAsync());
		}

		using var secondAdmin = CreateClient(_factory, await LoginLocalAsync(anon, "secondadmin@example.com", DefaultPassword));
		using (var deleteOtherAdmin = await secondAdmin.DeleteAsync($"/v2/users/{adminId}"))
		{
			Assert.That(deleteOtherAdmin.StatusCode, Is.EqualTo(HttpStatusCode.OK), await deleteOtherAdmin.Content.ReadAsStringAsync());
		}

		using (var removeOwnAdmin = await secondAdmin.PostAsJsonAsync($"/v2/users/{secondMe.Id}/roles", new DtoUserRoleRequest("Admin")))
		{
			Assert.That(removeOwnAdmin.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}

		using (var deleteSelfNow = await secondAdmin.DeleteAsync($"/v2/users/{secondMe.Id}"))
		{
			Assert.That(deleteSelfNow.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		}
	}

	[Test]
	public async Task ConcurrentAdminDeletions_LeaveAtLeastOneAdmin()
	{
		using var anon = CreateClient(_factory);
		using var sysAdmin = CreateClient(_factory, await LoginAdminAsync(anon));
		var sysMe = await sysAdmin.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);

		using var first = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "concur1"));
		using var second = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "concur2"));
		var firstMe = await first.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);
		var secondMe = await second.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);

		using (var addFirst = await sysAdmin.PostAsJsonAsync($"/v2/users/{firstMe!.Id}/roles", new DtoUserRoleRequest("Admin")))
		{
			Assert.That(addFirst.StatusCode, Is.EqualTo(HttpStatusCode.OK), await addFirst.Content.ReadAsStringAsync());
		}

		using (var addSecond = await sysAdmin.PostAsJsonAsync($"/v2/users/{secondMe!.Id}/roles", new DtoUserRoleRequest("Admin")))
		{
			Assert.That(addSecond.StatusCode, Is.EqualTo(HttpStatusCode.OK), await addSecond.Content.ReadAsStringAsync());
		}

		// Re-login so the bearer tokens include the newly assigned Admin role.
		using var firstAdmin = CreateClient(_factory, await LoginLocalAsync(anon, "concur1@example.com", DefaultPassword));
		using var secondAdmin = CreateClient(_factory, await LoginLocalAsync(anon, "concur2@example.com", DefaultPassword));

		// Remove the bootstrap admin so only the two concurrent targets remain as administrators.
		using (var removeBootstrap = await firstAdmin.DeleteAsync($"/v2/users/{sysMe!.Id}"))
		{
			Assert.That(removeBootstrap.StatusCode, Is.EqualTo(HttpStatusCode.OK), await removeBootstrap.Content.ReadAsStringAsync());
		}

		var deleteSecond = firstAdmin.DeleteAsync($"/v2/users/{secondMe.Id}");
		var deleteFirst = secondAdmin.DeleteAsync($"/v2/users/{firstMe.Id}");
		await Task.WhenAll(deleteSecond, deleteFirst);

		using (deleteSecond)
		using (deleteFirst)
		{
			var statuses = new[] { deleteSecond.Result.StatusCode, deleteFirst.Result.StatusCode };
			Assert.That(statuses, Does.Contain(HttpStatusCode.OK), "one cross-deletion should succeed");
		}

		using var scope = _factory.Services.CreateScope();
		var userManager = scope.ServiceProvider.GetRequiredService<UserManager<TblUser>>();
		var admins = await userManager.GetUsersInRoleAsync("Admin");
		Assert.That(admins, Is.Not.Empty, "concurrent admin deletions must never remove every administrator");
	}

	[Test]
	public async Task SelfServiceAccountDeletion_IsStillAllowedForNonAdminUsers()
	{
		using var anon = CreateClient(_factory);
		using var user = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "deleteme"));

		using var response = await user.DeleteAsync("/v2/identity/manage/account");

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
	}

	[Test]
	public async Task AdminRoleWrites_RemainAvailableWhileBackendReadOnly()
	{
		using var readOnlyFactory = new BackendReadOnlyFactory();
		await using var scopedFactory = readOnlyFactory;
		using var admin = await AdminClientAsync(readOnlyFactory);

		var role = await CreateRoleAsync(admin, "ReadOnlyRole");
		using var delete = await admin.DeleteAsync($"{RolesUrl}/{role.Id}");
		Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.OK));
	}

	sealed class BackendReadOnlyFactory : ExternalAuthIntegrationFactory
	{
		protected override bool BackendReadOnly => true;
	}
}
