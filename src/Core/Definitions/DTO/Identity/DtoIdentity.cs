namespace Definitions.DTO.Identity;

public record DtoRegisterRequest(string Email, string UserName, string Password);
public record DtoLoginRequest(string Email, string Password);

public record DtoInfoResponse(string Email, bool EmailIsConfirmed);

public record DtoRoleEntry(UniqueObjectId Id, string Name) : IHasId;
//public record DtoRoleDescriptor(UniqueObjectId Id, string Name) : DtoWithDbKey(Id), IHasId { }

public record DtoUserEntry(UniqueObjectId Id, string UserName) : IHasId;
//public record DtoUserDescriptor(UniqueObjectId Id, string Username, string Password) : DtoWithDbKey(Id), IHasId { }

/// <summary>Row shape for the user management list view.</summary>
public record DtoUserListEntry(
	UniqueObjectId Id,
	string UserName,
	string Email,
	ICollection<string> Roles) : IHasId;

/// <summary>Full user detail for the user management edit view.</summary>
public record DtoUserDetailDescriptor(
	UniqueObjectId Id,
	string UserName,
	string Email,
	bool EmailConfirmed,
	bool IsLockedOut,
	ICollection<string> Roles,
	ICollection<string> PermissionClaims,
	ICollection<DtoLinkedAuthor> LinkedAuthors) : IHasId;

/// <summary>An author pseudonym linked to a login user (users cannot self-claim authors).</summary>
public record DtoLinkedAuthor(UniqueObjectId Id, string Name);

/// <summary>The caller's like status for an object together with the public like count.</summary>
public record DtoObjectLikeState(UniqueObjectId ObjectId, bool Liked, int LikeCount);

/// <summary>The signed-in user's identity and granted permissions, used by BFF frontends.</summary>
public record DtoCurrentUser(
	UniqueObjectId Id,
	string UserName,
	string Email,
	bool EmailIsConfirmed,
	ICollection<string> Roles,
	ICollection<string> Permissions,
	IReadOnlyList<DtoLinkedAuthor>? LinkedAuthors = null) : IHasId;

/// <summary>Request body for toggling a user's membership of a role.</summary>
public record DtoUserRoleRequest(string Role);

/// <summary>Request body for toggling a user's permission claim.</summary>
public record DtoUserClaimRequest(string Claim);

/// <summary>Request body for setting a user's display name (username).</summary>
public record DtoUserDisplayNameRequest(string DisplayName);

/// <summary>Request body for refreshing an access token.</summary>
public record DtoRefreshTokenRequest(string RefreshToken);

/// <summary>Response body containing a generated password-reset token.</summary>
public record DtoPasswordResetTokenResponse(string Token);

/// <summary>Public description of an enabled external sign-in provider.</summary>
public record DtoExternalProviderDescriptor(string Provider, string DisplayName);

/// <summary>Status of an external sign-in provider for the signed-in account.</summary>
public record DtoExternalProviderStatus(string Provider, string DisplayName, bool IsLinked, bool CanUnlink);

/// <summary>The signed-in account's connected sign-in methods.</summary>
public record DtoAccountProviders(IReadOnlyList<DtoExternalProviderStatus> Providers, bool HasLocalPassword);

/// <summary>
/// Request body for the external sign-in handoff exchange. Desktop/native clients exchange a
/// one-time native sign-in code by supplying their PKCE <see cref="CodeVerifier"/>; the web BFF
/// omits it and authenticates with its confidential client credentials instead.
/// </summary>
public record DtoExternalExchangeRequest(string Code, string? CodeVerifier = null);

/// <summary>Identity access/refresh token pair returned by the sign-in handoff exchange.</summary>
public record DtoIdentityTokenResponse(string TokenType, string AccessToken, long ExpiresIn, string RefreshToken);

/// <summary>Access token pair returned by the built-in <c>/v2/identity/refresh</c> endpoint.</summary>
public record DtoAccessTokenResponse(string TokenType, string AccessToken, long ExpiresIn, string? RefreshToken = null);

/// <summary>Response body for the BFF-to-API sign-in handoff exchange.</summary>
public record DtoExternalExchangeResponse(DtoIdentityTokenResponse Tokens, DtoCurrentUser User);

/// <summary>Short-lived challenge URL that starts an explicit account-linking flow.</summary>
public record DtoExternalLinkChallenge(string ChallengeUrl);

/// <summary>Request body for linking an author pseudonym to a login user (admin/curator only).</summary>
public record DtoUserAuthorRequest(UniqueObjectId AuthorId);

/// <summary>Self-service GDPR data export for the signed-in account.</summary>
public record DtoAccountExport(
	DtoAccountExportProfile Profile,
	IReadOnlyList<string> LinkedProviders,
	IReadOnlyList<DtoLinkedAuthor> LinkedAuthors,
	IReadOnlyList<DtoAccountExportLike> Likes,
	IReadOnlyList<DtoAccountExportPack> ObjectPacks,
	IReadOnlyList<DtoAccountExportPack> ScenarioPacks,
	IReadOnlyList<string> Roles,
	IReadOnlyList<string> Permissions,
	DateTimeOffset ExportedAtUtc);

public record DtoAccountExportProfile(
	UniqueObjectId Id,
	string UserName,
	string? Email,
	bool EmailConfirmed,
	DateTimeOffset? CreatedAtUtc);

public record DtoAccountExportLike(
	UniqueObjectId ObjectId,
	string? Name,
	string? ObjectType,
	DateTimeOffset LikedAtUtc);

public record DtoAccountExportPack(
	UniqueObjectId Id,
	string Name,
	string? Description,
	DateTimeOffset? CreatedAtUtc);