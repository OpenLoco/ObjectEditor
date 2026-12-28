using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ObjectService.Identity.ExternalAuth;

namespace ObjectService.Services;

/// <summary>
/// Builds the self-service GDPR data export for a signed-in user. Only the caller's own data is
/// included: profile fields, linked external provider names, linked author pseudonyms, liked object
/// references and owned object/scenario packs. Never includes secrets, tokens, hashes or other users' data.
/// </summary>
public interface IAccountExportService
{
	Task<DtoAccountExport?> ExportAsync(UniqueObjectId userId, CancellationToken ct = default);
}

public sealed class AccountExportService(
	LocoDbContext db,
	UserManager<TblUser> userManager,
	IExternalAuthProviderRegistry providers) : IAccountExportService
{
	public async Task<DtoAccountExport?> ExportAsync(UniqueObjectId userId, CancellationToken ct = default)
	{
		var user = await userManager.FindByIdAsync(userId.ToString());
		if (user is null)
		{
			return null;
		}

		var roles = (await userManager.GetRolesAsync(user))
			.OrderBy(r => r, StringComparer.Ordinal)
			.ToArray();
		var permissions = (await userManager.GetClaimsAsync(user))
			.Where(c => c.Type == LocoPermissions.ClaimType)
			.Select(c => c.Value)
			.Distinct(StringComparer.Ordinal)
			.OrderBy(v => v, StringComparer.Ordinal)
			.ToArray();

		var linkedProviders = await db.UserLogins
			.AsNoTracking()
			.Where(l => l.UserId == userId)
			.Select(l => l.LoginProvider)
			.ToListAsync(ct);
		var providerNames = linkedProviders
			.Select(p => providers.Find(p)?.DisplayName ?? p)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.OrderBy(p => p, StringComparer.Ordinal)
			.ToArray();

		var linkedAuthors = await db.UserAuthors
			.AsNoTracking()
			.Where(ua => ua.UserId == userId)
			.OrderBy(ua => ua.Author!.Name)
			.Select(ua => new DtoLinkedAuthor(ua.AuthorId, ua.Author!.Name))
			.ToListAsync(ct);

		var likes = await db.UserObjectLikes
			.AsNoTracking()
			.Where(l => l.UserId == userId)
			.OrderByDescending(l => l.CreatedAtUtc)
			.Select(l => new { l.ObjectId, l.CreatedAtUtc, Name = l.Object!.Name, l.Object.ObjectType })
			.ToListAsync(ct);
		var likeEntries = likes
			.Select(l => new DtoAccountExportLike(l.ObjectId, l.Name, l.ObjectType.ToString(), ToUtcOffset(l.CreatedAtUtc)))
			.ToArray();

		var objectPacks = await db.ObjectPacks
			.AsNoTracking()
			.Where(p => p.OwnerUserId == userId)
			.OrderBy(p => p.Name)
			.Select(p => new { p.Id, p.Name, p.Description, p.UploadedDate })
			.ToListAsync(ct);
		var scenarioPacks = await db.ScenarioPacks
			.AsNoTracking()
			.Where(p => p.OwnerUserId == userId)
			.OrderBy(p => p.Name)
			.Select(p => new { p.Id, p.Name, p.Description, p.UploadedDate })
			.ToListAsync(ct);

		var profile = new DtoAccountExportProfile(
			user.Id,
			user.UserName ?? string.Empty,
			user.Email,
			user.EmailConfirmed,
			CreatedAtUtc: null);

		return new DtoAccountExport(
			profile,
			providerNames,
			linkedAuthors,
			likeEntries,
			[.. objectPacks.Select(p => new DtoAccountExportPack(p.Id, p.Name, p.Description, ToUtcOffset(p.UploadedDate.ToDateTime(TimeOnly.MinValue))))],
			[.. scenarioPacks.Select(p => new DtoAccountExportPack(p.Id, p.Name, p.Description, ToUtcOffset(p.UploadedDate.ToDateTime(TimeOnly.MinValue))))],
			roles,
			permissions,
			DateTimeOffset.UtcNow);
	}

	private static DateTimeOffset ToUtcOffset(DateTime value) =>
		new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}