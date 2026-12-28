using System.Security.Claims;
using Definitions.Identity;
using NUnit.Framework;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class WebPermissionsTests
{
	private static ClaimsPrincipal Principal(params Claim[] claims)
		=> new(new ClaimsIdentity(claims, "test"));

	[Test]
	public void AdminRole_HasEveryPermissionAndCanCurate()
	{
		var admin = Principal(new Claim(ClaimTypes.Role, WebPermissions.AdminRole));

		Assert.That(admin.IsAdmin(), Is.True);
		Assert.That(admin.CanCurate(), Is.True);
		Assert.That(admin.CanCreateObjectPacks(), Is.True);
		Assert.That(admin.CanModifyObjectPacks(), Is.True);
		Assert.That(admin.CanModifyScenarioPacks(), Is.True);
		foreach (var permission in LocoPermissions.All)
		{
			Assert.That(admin.HasPermission(permission), Is.True, permission);
		}
	}

	[Test]
	public void PermissionClaims_GrantOnlyMatchingPermissions()
	{
		var user = Principal(
			new Claim(LocoPermissions.ClaimType, LocoPermissions.ObjectPacksCreate),
			new Claim(LocoPermissions.ClaimType, LocoPermissions.TagsManage));

		Assert.That(user.IsAdmin(), Is.False);
		Assert.That(user.CanCreateObjectPacks(), Is.True);
		Assert.That(user.CanModifyObjectPacks(), Is.False);
		Assert.That(user.CanModifyScenarioPacks(), Is.False);
		Assert.That(user.CanCurate(), Is.True);
	}

	[Test]
	public void Anonymous_HasNoPermissions()
	{
		Assert.That(((ClaimsPrincipal?)null).IsAdmin(), Is.False);
		Assert.That(new ClaimsPrincipal().CanCurate(), Is.False);
		Assert.That(Principal().HasPermission(LocoPermissions.ObjectPacksCreate), Is.False);
	}
}