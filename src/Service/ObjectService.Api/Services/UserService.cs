using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using ObjectService.Identity;
using System.Security.Claims;
using System.Linq;

namespace ObjectService.Services;

/// <summary>
/// The outcome of a user-management operation that can fail with a client-facing message,
/// mirroring the shape used by <see cref="ObjectQueryService"/>'s <c>UploadResult</c>.
/// </summary>
public record UserOperationResult<T>(bool Success, T? Value, string? ErrorMessage, int StatusCode)
{
	public static UserOperationResult<T> Ok(T value) => new(true, value, null, 200);
	public static UserOperationResult<T> NotFound() => new(false, default, null, 404);
	public static UserOperationResult<T> Problem(string? errorMessage, int statusCode = 400) => new(false, default, errorMessage, statusCode);
}

/// <summary>
/// Identity-backed user management that backs the <c>/v2/users</c> routes. Unlike the plain
/// CRUD services this goes through <see cref="UserManager{TUser}"/> (and
/// <see cref="IUserStore{TUser}"/> for email confirmation) so roles, claims and lockout
/// state are handled correctly.
/// </summary>
public interface IUserService
{
	Task<IEnumerable<DtoUserListEntry>> ListAsync(CancellationToken ct);
	Task<DtoUserEntry?> GetAsync(UniqueObjectId id, CancellationToken ct);
	Task<DtoUserDetailDescriptor?> GetDetailAsync(UniqueObjectId id, CancellationToken ct);
	Task<UserOperationResult<DtoUserEntry>> UpdateDisplayNameAsync(UniqueObjectId id, string? displayName, CancellationToken ct);
	Task<UserOperationResult<bool>> DeleteAsync(UniqueObjectId id, CancellationToken ct);
	Task<UserOperationResult<bool>> AdminDeleteAsync(UniqueObjectId id, CancellationToken ct);
	Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleRoleAsync(UniqueObjectId id, string? role, CancellationToken ct);
	Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleClaimAsync(UniqueObjectId id, string? claim, CancellationToken ct);
	Task<UserOperationResult<DtoUserDetailDescriptor>> LinkAuthorAsync(UniqueObjectId id, UniqueObjectId authorId, CancellationToken ct);
	Task<UserOperationResult<DtoUserDetailDescriptor>> UnlinkAuthorAsync(UniqueObjectId id, UniqueObjectId authorId, CancellationToken ct);
	Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleLockoutAsync(UniqueObjectId id, CancellationToken ct);
	Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleEmailConfirmedAsync(UniqueObjectId id, CancellationToken ct);
	Task<DtoPasswordResetTokenResponse?> ForcePasswordResetAsync(UniqueObjectId id, CancellationToken ct);
}

public class UserService : IUserService
{
	/// <summary>
	/// Serialises the last-admin count and the mutation it guards across all admin-removal paths
	/// (account deletion and Admin role removal). Without this, two concurrent requests can each
	/// observe two administrators and both remove an admin, leaving the service with none.
	/// </summary>
	private static readonly SemaphoreSlim AdminMutationLock = new(1, 1);

	private readonly LocoDbContext _db;
	private readonly UserManager<TblUser> _userManager;
	private readonly RoleManager<TblUserRole> _roleManager;
	private readonly IUserStore<TblUser> _userStore;
	private readonly IHttpContextAccessor _httpContextAccessor;

	public UserService(
		LocoDbContext db,
		UserManager<TblUser> userManager,
		RoleManager<TblUserRole> roleManager,
		IUserStore<TblUser> userStore,
		IHttpContextAccessor httpContextAccessor)
	{
		_db = db;
		_userManager = userManager;
		_roleManager = roleManager;
		_userStore = userStore;
		_httpContextAccessor = httpContextAccessor;
	}

	public async Task<IEnumerable<DtoUserListEntry>> ListAsync(CancellationToken ct)
	{
		var roleNameById = await _db.Roles.ToDictionaryAsync(r => r.Id, r => r.Name ?? string.Empty, ct);
		var userRoles = await _db.UserRoles.ToListAsync(ct);

		var users = await _db.Users.OrderBy(u => u.UserName).ToListAsync(ct);
		return users.Select(u => new DtoUserListEntry(
			u.Id,
			u.UserName ?? string.Empty,
			u.Email ?? string.Empty,
			[.. userRoles.Where(ur => ur.UserId == u.Id && roleNameById.ContainsKey(ur.RoleId)).Select(ur => roleNameById[ur.RoleId])]));
	}

	public async Task<DtoUserEntry?> GetAsync(UniqueObjectId id, CancellationToken ct)
	{
		var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
		return user != null ? new DtoUserEntry(user.Id, user.UserName ?? string.Empty) : null;
	}

	public async Task<DtoUserDetailDescriptor?> GetDetailAsync(UniqueObjectId id, CancellationToken ct)
	{
		var user = await FindAsync(id, ct);
		return user == null ? null : await BuildDetailAsync(user, ct);
	}

	public async Task<UserOperationResult<DtoUserEntry>> UpdateDisplayNameAsync(UniqueObjectId id, string? displayName, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(displayName))
		{
			return UserOperationResult<DtoUserEntry>.Problem("UserName required");
		}

		var user = await _userManager.FindByIdAsync(id.ToString());
		if (user == null)
		{
			return UserOperationResult<DtoUserEntry>.NotFound();
		}

		var result = await _userManager.SetUserNameAsync(user, displayName.Trim());
		return result.Succeeded
			? UserOperationResult<DtoUserEntry>.Ok(new DtoUserEntry(user.Id, user.UserName ?? string.Empty))
			: UserOperationResult<DtoUserEntry>.Problem(JoinErrors(result));
	}

	public Task<UserOperationResult<bool>> DeleteAsync(UniqueObjectId id, CancellationToken ct)
		=> DeleteCoreAsync(id, preventSelfDelete: false, ct);

	/// <summary>
	/// Admin-initiated deletion from the user-management area. In addition to the last-admin guard it
	/// refuses self-deletion so an administrator cannot lock themselves out.
	/// </summary>
	public Task<UserOperationResult<bool>> AdminDeleteAsync(UniqueObjectId id, CancellationToken ct)
		=> DeleteCoreAsync(id, preventSelfDelete: true, ct);

	async Task<UserOperationResult<bool>> DeleteCoreAsync(UniqueObjectId id, bool preventSelfDelete, CancellationToken ct)
	{
		var user = await _userManager.FindByIdAsync(id.ToString());
		if (user == null)
		{
			return UserOperationResult<bool>.NotFound();
		}

		if (preventSelfDelete && GetCallerUserId() == id)
		{
			return UserOperationResult<bool>.Problem("You cannot delete your own account from user management.");
		}

		await AdminMutationLock.WaitAsync(ct);
		try
		{
			if (await IsLastAdminAsync(user))
			{
				return UserOperationResult<bool>.Problem("Cannot delete the last administrator account.");
			}

			_ = await _userManager.UpdateSecurityStampAsync(user);
			await EraseOwnedDataAsync(user.Id, ct);
			var result = await _userManager.DeleteAsync(user);
			return result.Succeeded
				? UserOperationResult<bool>.Ok(true)
				: UserOperationResult<bool>.Problem(JoinErrors(result));
		}
		finally
		{
			_ = AdminMutationLock.Release();
		}
	}

	public async Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleRoleAsync(UniqueObjectId id, string? role, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(role))
		{
			return UserOperationResult<DtoUserDetailDescriptor>.Problem("Role required");
		}

		var roleEntity = await _roleManager.FindByNameAsync(role.Trim());
		if (roleEntity is null)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.Problem($"Role '{role}' does not exist.", StatusCodes.Status404NotFound);
		}

		var canonicalRoleName = roleEntity.Name!;
		var user = await FindAsync(id, ct);
		if (user == null)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.NotFound();
		}

		var isAdminRole = string.Equals(canonicalRoleName, RoleService.AdminRoleName, StringComparison.Ordinal);
		if (isAdminRole)
		{
			await AdminMutationLock.WaitAsync(ct);
		}

		try
		{
			var isInRole = await _userManager.IsInRoleAsync(user, canonicalRoleName);
			if (isInRole && isAdminRole)
			{
				if (GetCallerUserId() == id)
				{
					return UserOperationResult<DtoUserDetailDescriptor>.Problem("You cannot remove the Admin role from your own account.");
				}

				if (await IsLastAdminAsync(user))
				{
					return UserOperationResult<DtoUserDetailDescriptor>.Problem("Cannot remove the Admin role from the last administrator.");
				}
			}

			var result = isInRole
				? await _userManager.RemoveFromRoleAsync(user, canonicalRoleName)
				: await _userManager.AddToRoleAsync(user, canonicalRoleName);
			if (!result.Succeeded)
			{
				return UserOperationResult<DtoUserDetailDescriptor>.Problem(JoinErrors(result));
			}

			return UserOperationResult<DtoUserDetailDescriptor>.Ok(await BuildDetailAsync(user, ct));
		}
		finally
		{
			if (isAdminRole)
			{
				_ = AdminMutationLock.Release();
			}
		}
	}

	public async Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleClaimAsync(UniqueObjectId id, string? claim, CancellationToken ct)
	{
		var cleanClaim = claim?.Trim();
		if (string.IsNullOrEmpty(cleanClaim))
		{
			return UserOperationResult<DtoUserDetailDescriptor>.Problem("Claim required");
		}

		if (!LocoPermissions.All.Contains(cleanClaim, StringComparer.Ordinal))
		{
			return UserOperationResult<DtoUserDetailDescriptor>.Problem("Unknown permission.");
		}

		var user = await FindAsync(id, ct);
		if (user == null)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.NotFound();
		}

		var existing = (await _userManager.GetClaimsAsync(user))
			.FirstOrDefault(c => c.Type == LocoPermissions.ClaimType && c.Value == cleanClaim);

		var result = existing != null
			? await _userManager.RemoveClaimAsync(user, existing)
			: await _userManager.AddClaimAsync(user, new Claim(LocoPermissions.ClaimType, cleanClaim));
		if (!result.Succeeded)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.Problem(JoinErrors(result));
		}

		return UserOperationResult<DtoUserDetailDescriptor>.Ok(await BuildDetailAsync(user, ct));
	}

	public async Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleLockoutAsync(UniqueObjectId id, CancellationToken ct)
	{
		var user = await FindAsync(id, ct);
		if (user == null)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.NotFound();
		}

		if (await _userManager.IsLockedOutAsync(user))
		{
			_ = await _userManager.SetLockoutEndDateAsync(user, null);
		}
		else
		{
			if (GetCallerUserId() == id)
			{
				return UserOperationResult<DtoUserDetailDescriptor>.Problem("You cannot lock your own account.");
			}

			_ = await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(100));
		}

		user = await FindAsync(id, ct) ?? user;
		return UserOperationResult<DtoUserDetailDescriptor>.Ok(await BuildDetailAsync(user, ct));
	}

	public async Task<UserOperationResult<DtoUserDetailDescriptor>> ToggleEmailConfirmedAsync(UniqueObjectId id, CancellationToken ct)
	{
		var user = await FindAsync(id, ct);
		if (user == null)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.NotFound();
		}

		if (!await _userManager.IsEmailConfirmedAsync(user))
		{
			var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
			_ = await _userManager.ConfirmEmailAsync(user, token);
		}
		else if (_userStore is IUserEmailStore<TblUser> emailStore)
		{
			await emailStore.SetEmailConfirmedAsync(user, false, ct);
			_ = await _db.SaveChangesAsync(ct);
		}

		return UserOperationResult<DtoUserDetailDescriptor>.Ok(await BuildDetailAsync(user, ct));
	}

	public async Task<DtoPasswordResetTokenResponse?> ForcePasswordResetAsync(UniqueObjectId id, CancellationToken ct)
	{
		var user = await _userManager.FindByIdAsync(id.ToString());
		if (user == null)
		{
			return null;
		}

		var token = await _userManager.GeneratePasswordResetTokenAsync(user);
		return new DtoPasswordResetTokenResponse(token);
	}

	public async Task<UserOperationResult<DtoUserDetailDescriptor>> LinkAuthorAsync(UniqueObjectId id, UniqueObjectId authorId, CancellationToken ct)
	{
		var user = await FindAsync(id, ct);
		if (user == null || !await _db.Authors.AnyAsync(a => a.Id == authorId, ct))
		{
			return UserOperationResult<DtoUserDetailDescriptor>.NotFound();
		}

		if (!await _db.UserAuthors.AnyAsync(ua => ua.UserId == id && ua.AuthorId == authorId, ct))
		{
			_ = _db.UserAuthors.Add(new TblUserAuthor { UserId = id, AuthorId = authorId });
			_ = await _db.SaveChangesAsync(ct);
		}

		return UserOperationResult<DtoUserDetailDescriptor>.Ok(await BuildDetailAsync(user, ct));
	}

	public async Task<UserOperationResult<DtoUserDetailDescriptor>> UnlinkAuthorAsync(UniqueObjectId id, UniqueObjectId authorId, CancellationToken ct)
	{
		var user = await FindAsync(id, ct);
		if (user == null)
		{
			return UserOperationResult<DtoUserDetailDescriptor>.NotFound();
		}

		var existing = await _db.UserAuthors.FirstOrDefaultAsync(ua => ua.UserId == id && ua.AuthorId == authorId, ct);
		if (existing != null)
		{
			_ = _db.UserAuthors.Remove(existing);
			_ = await _db.SaveChangesAsync(ct);
		}

		return UserOperationResult<DtoUserDetailDescriptor>.Ok(await BuildDetailAsync(user, ct));
	}

	async Task<TblUser?> FindAsync(UniqueObjectId id, CancellationToken ct)
		=> await _db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);

	UniqueObjectId? GetCallerUserId()
	{
		var claim = _httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
		return ulong.TryParse(claim, out var id) ? id : null;
	}

	async Task<bool> IsLastAdminAsync(TblUser user)
	{
		if (!await _userManager.IsInRoleAsync(user, RoleService.AdminRoleName))
		{
			return false;
		}

		var admins = await _userManager.GetUsersInRoleAsync(RoleService.AdminRoleName);
		return admins.Count <= 1;
	}

	/// <summary>
	/// Account erasure: deletes the user's owned packs and outstanding handoff codes, and releases
	/// ownership of their uploaded catalogue objects (the objects and author pseudonyms themselves are
	/// retained). Identity-owned rows (external logins, tokens, likes, user-author links, roles and
	/// claims) are removed by <see cref="UserManager{TUser}.DeleteAsync"/> and the database cascades.
	/// The security stamp is rotated first so any outstanding tokens/cookies fail validation even if
	/// the delete is retried.
	/// </summary>
	async Task EraseOwnedDataAsync(UniqueObjectId userId, CancellationToken ct)
	{
		var ownedObjects = await _db.Objects.Where(o => o.OwnerUserId == userId).ToListAsync(ct);
		foreach (var obj in ownedObjects)
		{
			obj.OwnerUserId = null;
		}

		var ownedObjectPacks = await _db.ObjectPacks.Where(p => p.OwnerUserId == userId).ToListAsync(ct);
		_db.ObjectPacks.RemoveRange(ownedObjectPacks);

		var ownedScenarioPacks = await _db.ScenarioPacks.Where(p => p.OwnerUserId == userId).ToListAsync(ct);
		_db.ScenarioPacks.RemoveRange(ownedScenarioPacks);

		var handoffCodes = await _db.IdentityHandoffCodes.Where(c => c.UserId == userId).ToListAsync(ct);
		_db.IdentityHandoffCodes.RemoveRange(handoffCodes);

		_ = await _db.SaveChangesAsync(ct);
	}

	async Task<DtoUserDetailDescriptor> BuildDetailAsync(TblUser user, CancellationToken ct)
	{
		var roles = await _userManager.GetRolesAsync(user);
		var claims = await _userManager.GetClaimsAsync(user);
		var isLockedOut = await _userManager.IsLockedOutAsync(user);
		var linkedAuthors = await _db.UserAuthors
			.AsNoTracking()
			.Where(ua => ua.UserId == user.Id)
			.OrderBy(ua => ua.Author!.Name)
			.Select(ua => new DtoLinkedAuthor(ua.AuthorId, ua.Author!.Name))
			.ToListAsync(ct);

		return new DtoUserDetailDescriptor(
			user.Id,
			user.UserName ?? string.Empty,
			user.Email ?? string.Empty,
			user.EmailConfirmed,
			isLockedOut,
			[.. roles],
			[.. claims.Where(c => c.Type == LocoPermissions.ClaimType).Select(c => c.Value)],
			linkedAuthors);
	}

	static string JoinErrors(IdentityResult result)
		=> string.Join("; ", result.Errors.Select(e => e.Description));
}
