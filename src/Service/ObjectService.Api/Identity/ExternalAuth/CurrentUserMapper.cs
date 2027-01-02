using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ObjectService.Identity.ExternalAuth;

public static class CurrentUserMapper
{
	public static async Task<DtoCurrentUser> ToCurrentUserAsync(
		TblUser user,
		UserManager<TblUser> userManager,
		LocoDbContext db,
		CancellationToken ct = default)
	{
		var roles = (await userManager.GetRolesAsync(user))
			.OrderBy(r => r, StringComparer.Ordinal)
			.ToArray();
		var directPermissions = (await userManager.GetClaimsAsync(user))
			.Where(c => string.Equals(c.Type, LocoPermissions.ClaimType, StringComparison.Ordinal))
			.Select(c => c.Value);
		var roleNames = roles.ToList();
		var roleIds = roleNames.Count == 0
			? []
			: await db.Roles
				.AsNoTracking()
				.Where(r => r.Name != null && roleNames.Contains(r.Name))
				.Select(r => r.Id)
				.ToListAsync(ct);
		var rolePermissions = roleIds.Count == 0
			? []
			: await db.RoleClaims
				.AsNoTracking()
				.Where(rc => rc.ClaimType == LocoPermissions.ClaimType && roleIds.Contains(rc.RoleId))
				.Select(rc => rc.ClaimValue)
				.Where(v => v != null)
				.ToListAsync(ct);
		var permissions = directPermissions
			.Concat(rolePermissions.Select(v => v!))
			.Distinct(StringComparer.Ordinal)
			.OrderBy(v => v, StringComparer.Ordinal)
			.ToArray();
		var linkedAuthors = await db.UserAuthors
			.AsNoTracking()
			.Where(ua => ua.UserId == user.Id)
			.OrderBy(ua => ua.Author!.Name)
			.Select(ua => new DtoLinkedAuthor(ua.AuthorId, ua.Author!.Name))
			.ToListAsync(ct);

		return new DtoCurrentUser(
			user.Id,
			user.UserName ?? string.Empty,
			user.Email ?? string.Empty,
			user.EmailConfirmed,
			roles,
			permissions,
			linkedAuthors);
	}
}
