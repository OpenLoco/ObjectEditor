using Definitions.Identity;
using System.Security.Claims;

namespace ObjectService.Identity;

public static class ClaimsPrincipalExtensions
{
	public static bool HasPermission(this ClaimsPrincipal? user, string permission)
		=> user is { } principal &&
		(principal.IsInRole("Admin") || principal.HasClaim(LocoPermissions.ClaimType, permission));

	public static bool IsCurator(this ClaimsPrincipal? user)
		=> user is { } principal &&
		(principal.IsInRole("Admin") ||
		 principal.HasClaim(LocoPermissions.ClaimType, LocoPermissions.TagsManage) ||
		 principal.HasClaim(LocoPermissions.ClaimType, LocoPermissions.LicenceManage) ||
		 principal.HasClaim(LocoPermissions.ClaimType, LocoPermissions.AuthorManage));
}