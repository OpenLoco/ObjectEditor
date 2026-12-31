namespace Definitions.DTO.Identity;

/// <summary>Full role detail for the admin role-management pages.</summary>
public record DtoRoleDetailDescriptor(
	UniqueObjectId Id,
	string Name,
	bool IsProtected,
	ICollection<string> PermissionClaims,
	int UserCount) : IHasId;

/// <summary>Request body for creating a role.</summary>
public record DtoRoleCreateRequest(string Name);

/// <summary>Request body for renaming a role.</summary>
public record DtoRoleUpdateRequest(string Name);

/// <summary>Request body for toggling a permission claim on a role.</summary>
public record DtoRoleClaimRequest(string Claim);
