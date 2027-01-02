using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace ObjectService.Services;

/// <summary>The outcome of a role-management operation that can fail with a client-facing message.</summary>
public record RoleOperationResult<T>(bool Success, T? Value, string? ErrorMessage, int StatusCode)
{
	public static RoleOperationResult<T> Ok(T value) => new(true, value, null, 200);
	public static RoleOperationResult<T> NotFound() => new(false, default, null, 404);
	public static RoleOperationResult<T> Problem(string? errorMessage, int statusCode = 400) => new(false, default, errorMessage, statusCode);
}

/// <summary>
/// Identity-backed role administration for <c>/v2/roles</c>: create, rename, delete, and manage the
/// permission claims carried by a role. The built-in <c>Admin</c> role is protected from rename/delete
/// and implicitly grants every permission, and roles that still have members cannot be deleted.
/// </summary>
public interface IRoleService
{
	Task<IEnumerable<DtoRoleEntry>> ListAsync(CancellationToken ct);
	Task<DtoRoleEntry?> GetAsync(UniqueObjectId id, CancellationToken ct);
	Task<DtoRoleDetailDescriptor?> GetDetailAsync(UniqueObjectId id, CancellationToken ct);
	Task<RoleOperationResult<DtoRoleDetailDescriptor>> CreateAsync(string? name, CancellationToken ct);
	Task<RoleOperationResult<DtoRoleDetailDescriptor>> RenameAsync(UniqueObjectId id, string? name, CancellationToken ct);
	Task<RoleOperationResult<bool>> DeleteAsync(UniqueObjectId id, CancellationToken ct);
	Task<RoleOperationResult<DtoRoleDetailDescriptor>> ToggleClaimAsync(UniqueObjectId id, string? claim, CancellationToken ct);
}

public sealed class RoleService(LocoDbContext db, RoleManager<TblUserRole> roleManager) : IRoleService
{
	public const string AdminRoleName = "Admin";
	private const int MaxRoleNameLength = 256;

	public async Task<IEnumerable<DtoRoleEntry>> ListAsync(CancellationToken ct)
		=> await db.Roles
			.AsNoTracking()
			.OrderBy(r => r.Name)
			.Select(r => new DtoRoleEntry(r.Id, r.Name ?? string.Empty))
			.ToListAsync(ct);

	public async Task<DtoRoleEntry?> GetAsync(UniqueObjectId id, CancellationToken ct)
		=> await db.Roles
			.AsNoTracking()
			.Where(r => r.Id == id)
			.Select(r => new DtoRoleEntry(r.Id, r.Name ?? string.Empty))
			.FirstOrDefaultAsync(ct);

	public async Task<DtoRoleDetailDescriptor?> GetDetailAsync(UniqueObjectId id, CancellationToken ct)
	{
		var role = await roleManager.FindByIdAsync(id.ToString());
		return role is null ? null : await BuildDetailAsync(role, ct);
	}

	public async Task<RoleOperationResult<DtoRoleDetailDescriptor>> CreateAsync(string? name, CancellationToken ct)
	{
		var validation = ValidateName(name, out var cleanName);
		if (validation is not null)
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem(validation);
		}

		if (await roleManager.RoleExistsAsync(cleanName))
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem("A role with the same name already exists.", 409);
		}

		var role = new TblUserRole { Name = cleanName };
		var result = await roleManager.CreateAsync(role);
		if (!result.Succeeded)
		{
			var duplicate = result.Errors.Any(e => e.Code.Contains("Duplicate", StringComparison.OrdinalIgnoreCase));
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem(JoinErrors(result), duplicate ? 409 : 400);
		}

		return RoleOperationResult<DtoRoleDetailDescriptor>.Ok(await BuildDetailAsync(role, ct));
	}

	public async Task<RoleOperationResult<DtoRoleDetailDescriptor>> RenameAsync(UniqueObjectId id, string? name, CancellationToken ct)
	{
		var role = await roleManager.FindByIdAsync(id.ToString());
		if (role is null)
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.NotFound();
		}

		if (IsProtected(role))
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem("The Admin role cannot be renamed.");
		}

		var validation = ValidateName(name, out var cleanName);
		if (validation is not null)
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem(validation);
		}

		if (string.Equals(role.Name, cleanName, StringComparison.Ordinal))
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Ok(await BuildDetailAsync(role, ct));
		}

		var existing = await roleManager.FindByNameAsync(cleanName);
		if (existing is not null && existing.Id != role.Id)
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem("A role with the same name already exists.", 409);
		}

		role.Name = cleanName;
		var rename = await roleManager.UpdateAsync(role);
		if (!rename.Succeeded)
		{
			var duplicate = rename.Errors.Any(e => e.Code.Contains("Duplicate", StringComparison.OrdinalIgnoreCase));
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem(JoinErrors(rename), duplicate ? 409 : 400);
		}

		return RoleOperationResult<DtoRoleDetailDescriptor>.Ok(await BuildDetailAsync(role, ct));
	}

	public async Task<RoleOperationResult<bool>> DeleteAsync(UniqueObjectId id, CancellationToken ct)
	{
		var role = await roleManager.FindByIdAsync(id.ToString());
		if (role is null)
		{
			return RoleOperationResult<bool>.NotFound();
		}

		if (IsProtected(role))
		{
			return RoleOperationResult<bool>.Problem("The Admin role cannot be deleted.");
		}

		var userCount = await db.UserRoles.CountAsync(ur => ur.RoleId == id, ct);
		if (userCount > 0)
		{
			return RoleOperationResult<bool>.Problem(
				$"This role is assigned to {userCount} user(s). Remove it from those users before deleting it.",
				409);
		}

		var result = await roleManager.DeleteAsync(role);
		return result.Succeeded
			? RoleOperationResult<bool>.Ok(true)
			: RoleOperationResult<bool>.Problem(JoinErrors(result));
	}

	public async Task<RoleOperationResult<DtoRoleDetailDescriptor>> ToggleClaimAsync(UniqueObjectId id, string? claim, CancellationToken ct)
	{
		var cleanClaim = claim?.Trim();
		if (string.IsNullOrEmpty(cleanClaim))
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem("Permission required.");
		}

		if (!LocoPermissions.All.Contains(cleanClaim, StringComparer.Ordinal))
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem("Unknown permission.");
		}

		var role = await roleManager.FindByIdAsync(id.ToString());
		if (role is null)
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.NotFound();
		}

		if (IsProtected(role))
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem("The Admin role implicitly grants every permission.");
		}

		var claims = await roleManager.GetClaimsAsync(role);
		var existing = claims.FirstOrDefault(c => c.Type == LocoPermissions.ClaimType && c.Value == cleanClaim);
		var result = existing is not null
			? await roleManager.RemoveClaimAsync(role, existing)
			: await roleManager.AddClaimAsync(role, new Claim(LocoPermissions.ClaimType, cleanClaim));

		if (!result.Succeeded)
		{
			return RoleOperationResult<DtoRoleDetailDescriptor>.Problem(JoinErrors(result));
		}

		return RoleOperationResult<DtoRoleDetailDescriptor>.Ok(await BuildDetailAsync(role, ct));
	}

	async Task<DtoRoleDetailDescriptor> BuildDetailAsync(TblUserRole role, CancellationToken ct)
	{
		var claims = await roleManager.GetClaimsAsync(role);
		var permissionClaims = claims
			.Where(c => c.Type == LocoPermissions.ClaimType)
			.Select(c => c.Value)
			.Distinct(StringComparer.Ordinal)
			.OrderBy(v => v, StringComparer.Ordinal)
			.ToArray();
		var userCount = await db.UserRoles.CountAsync(ur => ur.RoleId == role.Id, ct);

		return new DtoRoleDetailDescriptor(
			role.Id,
			role.Name ?? string.Empty,
			IsProtected(role),
			permissionClaims,
			userCount);
	}

	static string? ValidateName(string? name, out string cleanName)
	{
		cleanName = name?.Trim() ?? string.Empty;
		if (cleanName.Length == 0)
		{
			return "Role name is required.";
		}

		if (cleanName.Length > MaxRoleNameLength)
		{
			return $"Role name must be at most {MaxRoleNameLength} characters.";
		}

		return null;
	}

	static bool IsProtected(TblUserRole role)
		=> string.Equals(role.Name, AdminRoleName, StringComparison.Ordinal);

	static string JoinErrors(IdentityResult result)
		=> string.Join("; ", result.Errors.Select(e => e.Description));
}
