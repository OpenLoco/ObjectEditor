namespace ObjectService;

/// <summary>A currently valid API access token and its expiry.</summary>
public sealed record ApiSessionToken(string AccessToken, DateTimeOffset ExpiresAt);

/// <summary>
/// Supplies API bearer tokens to <see cref="ApiClient"/> and performs single-flight refresh when
/// the server rejects a token. Implemented by the desktop account session.
/// </summary>
public interface IApiSessionProvider
{
	/// <summary>Returns a usable access token, refreshing proactively when it is about to expire.</summary>
	Task<ApiSessionToken?> GetAccessTokenAsync(CancellationToken cancellationToken = default);

	/// <summary>
	/// Refreshes after a 401. Returns the new token when another caller has already refreshed, or
	/// <see langword="null"/> when the session cannot be refreshed.
	/// </summary>
	Task<ApiSessionToken?> RefreshAsync(string failedAccessToken, CancellationToken cancellationToken = default);
}
