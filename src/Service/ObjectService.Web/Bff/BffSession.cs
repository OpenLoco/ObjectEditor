using Definitions.DTO.Identity;

namespace ObjectService.Web.Bff;

/// <summary>
/// Server-side state for one signed-in browser session. The API tokens never leave the server;
/// the browser only ever sees an opaque, HttpOnly session cookie.
/// </summary>
public sealed class BffSession(
	string id,
	DtoCurrentUser user,
	string accessToken,
	string? refreshToken,
	DateTimeOffset accessTokenExpiresAt,
	DateTimeOffset expiresAt)
{
	public string Id { get; } = id;
	public DtoCurrentUser User { get; set; } = user;
	public string AccessToken { get; set; } = accessToken;
	public string? RefreshToken { get; set; } = refreshToken;
	public DateTimeOffset AccessTokenExpiresAt { get; set; } = accessTokenExpiresAt;
	public DateTimeOffset ExpiresAt { get; } = expiresAt;
	internal SemaphoreSlim RefreshLock { get; } = new(1, 1);
}