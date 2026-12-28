using System.Security.Claims;
using Definitions.Identity;

namespace ObjectService.Web;

/// <summary>Permission checks shared by the UI and BFF endpoints, mirroring the API authorization policies.</summary>
public static class WebPermissions
{
	public const string AdminRole = "Admin";

	public static bool IsAdmin(this ClaimsPrincipal? user) => user?.IsInRole(AdminRole) == true;

	public static bool HasPermission(this ClaimsPrincipal? user, string permission)
		=> user is not null && (user.IsInRole(AdminRole) || user.HasClaim(LocoPermissions.ClaimType, permission));

	public static bool CanCurate(this ClaimsPrincipal? user)
		=> user is not null && (user.IsInRole(AdminRole)
			|| user.HasClaim(LocoPermissions.ClaimType, LocoPermissions.TagsManage)
			|| user.HasClaim(LocoPermissions.ClaimType, LocoPermissions.LicenceManage)
			|| user.HasClaim(LocoPermissions.ClaimType, LocoPermissions.AuthorManage));

	public static bool CanCreateObjectPacks(this ClaimsPrincipal? user)
		=> user.HasPermission(LocoPermissions.ObjectPacksCreate);

	public static bool CanModifyObjectPacks(this ClaimsPrincipal? user)
		=> user.HasPermission(LocoPermissions.ObjectPacksModify);

	public static bool CanModifyScenarioPacks(this ClaimsPrincipal? user)
		=> user.HasPermission(LocoPermissions.ScenarioPacksModify);
}