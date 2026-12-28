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
		var permissions = (await userManager.GetClaimsAsync(user))
			.Where(c => string.Equals(c.Type, LocoPermissions.ClaimType, StringComparison.Ordinal))
			.Select(c => c.Value)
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
