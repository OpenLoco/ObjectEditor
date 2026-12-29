using Avalonia;
using Avalonia.Threading;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Definitions.ObjectModels.Types;
using Microsoft.Extensions.Logging;
using ObjectService;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Gui.Services;

/// <summary>
/// Owns the desktop account state: native OAuth sign-in, secure session persistence, automatic
/// access-token refresh, logout and server switching. Permissions mirror the claims returned by the
/// API (the server remains the authority; these checks only keep the UI accurate).
/// </summary>
public sealed class AccountSession : ReactiveObject, IApiSessionProvider
{
	static readonly TimeSpan RefreshSkew = TimeSpan.FromSeconds(60);

	readonly ILogger logger;
	readonly ProtectedSessionStore sessionStore;
	readonly IBrowserLauncher? browserLauncher;
	readonly TimeProvider timeProvider;
	readonly TimeSpan loginTimeout;
	readonly SemaphoreSlim refreshLock = new(1, 1);
	readonly object stateLock = new();
	readonly HashSet<UniqueObjectId> ownedObjectIds = [];

	ApiClient? apiClient;
	DtoCurrentUser? currentUser;
	string accessToken = string.Empty;
	string? refreshToken;
	string tokenType = "Bearer";
	DateTimeOffset accessTokenExpiresAt;
	string? errorMessage;
	bool isBusy;
	bool isSessionExpired;
	int stateVersion;
	string serverAddress;

	public AccountSession(
		string serverAddress,
		ILogger logger,
		ProtectedSessionStore sessionStore,
		IBrowserLauncher? browserLauncher = null,
		TimeProvider? timeProvider = null,
		TimeSpan? loginTimeout = null)
	{
		this.serverAddress = serverAddress;
		this.logger = logger;
		this.sessionStore = sessionStore;
		this.browserLauncher = browserLauncher;
		this.timeProvider = timeProvider ?? TimeProvider.System;
		this.loginTimeout = loginTimeout ?? TimeSpan.FromMinutes(5);
	}

	/// <summary>Changes whenever any bindable account state or permission changes.</summary>
	public int StateVersion
	{
		get
		{
			lock (stateLock)
			{
				return stateVersion;
			}
		}
	}

	public string ServerAddress
	{
		get
		{
			lock (stateLock)
			{
				return serverAddress;
			}
		}
	}

	public DtoCurrentUser? CurrentUser
	{
		get
		{
			lock (stateLock)
			{
				return currentUser;
			}
		}
	}

	public bool IsSignedIn
	{
		get
		{
			lock (stateLock)
			{
				return currentUser is not null && !string.IsNullOrEmpty(accessToken);
			}
		}
	}

	public bool IsGuest => !IsSignedIn;

	public bool IsSessionExpired
	{
		get
		{
			lock (stateLock)
			{
				return isSessionExpired;
			}
		}
	}

	public bool IsBusy
	{
		get
		{
			lock (stateLock)
			{
				return isBusy;
			}
		}
	}

	public string? ErrorMessage
	{
		get
		{
			lock (stateLock)
			{
				return errorMessage;
			}
		}
	}

	public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

	public DateTimeOffset? AccessTokenExpiresAt
	{
		get
		{
			lock (stateLock)
			{
				return currentUser is null ? null : accessTokenExpiresAt;
			}
		}
	}

	public string DisplayName
	{
		get
		{
			lock (stateLock)
			{
				return currentUser?.UserName ?? "Guest";
			}
		}
	}

	public string AccountButtonText
		=> IsSignedIn
			? DisplayName
			: IsSessionExpired ? "Sign in (expired)" : "Guest";

	public string StatusText
		=> IsSignedIn
			? $"Signed in as {DisplayName}"
			: IsSessionExpired ? "Session expired - sign in again" : "Browsing as guest - click to sign in";

	public string SessionExpiryText
	{
		get
		{
			lock (stateLock)
			{
				if (currentUser is null)
				{
					return isSessionExpired ? "Session expired" : "Guest mode - no session";
				}

				return $"Session token expires {accessTokenExpiresAt.ToLocalTime():yyyy-MM-dd HH:mm} (auto-refresh)";
			}
		}
	}

	public string RolesText
		=> IsSignedIn
			? CurrentUser!.Roles.Count == 0 ? "None" : string.Join(", ", CurrentUser.Roles.OrderBy(r => r, StringComparer.Ordinal))
			: "None";

	public string PermissionsText
		=> IsSignedIn
			? CurrentUser!.Permissions.Count == 0 ? "None" : string.Join(", ", CurrentUser.Permissions.OrderBy(p => p, StringComparer.Ordinal))
			: "None";

	public string LinkedAuthorsText
	{
		get
		{
			if (!IsSignedIn || CurrentUser!.LinkedAuthors is not { Count: > 0 } authors)
			{
				return "None";
			}

			return string.Join(", ", authors.Select(a => a.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
		}
	}

	public bool IsAdmin => IsSignedIn && CurrentUser!.Roles.Any(r => string.Equals(r, "Admin", StringComparison.OrdinalIgnoreCase));

	public bool HasPermission(string permission)
		=> IsSignedIn && (IsAdmin || CurrentUser!.Permissions.Any(p => string.Equals(p, permission, StringComparison.OrdinalIgnoreCase)));

	/// <summary>Mirrors the API's Curator policy: Admin or any curation permission.</summary>
	public bool CanCurate => IsSignedIn
		&& (IsAdmin
			|| HasPermission(LocoPermissions.TagsManage)
			|| HasPermission(LocoPermissions.LicenceManage)
			|| HasPermission(LocoPermissions.AuthorManage));

	public bool CanCreateObjectPacks => IsSignedIn;

	public bool CanModifyObjectPacks => HasPermission(LocoPermissions.ObjectPacksModify);

	public bool CanModifyScenarioPacks => HasPermission(LocoPermissions.ScenarioPacksModify);

	public bool CanManageAuthors => IsSignedIn && (IsAdmin || HasPermission(LocoPermissions.AuthorManage));

	public IReadOnlySet<UniqueObjectId> OwnedObjectIds
	{
		get
		{
			lock (stateLock)
			{
				return ownedObjectIds.ToHashSet();
			}
		}
	}

	public bool IsOwnedObject(UniqueObjectId id)
	{
		lock (stateLock)
		{
			return ownedObjectIds.Contains(id);
		}
	}

	/// <summary>Records a newly uploaded cloud object as owned by the signed-in account without waiting for a list refresh.</summary>
	public void MarkObjectOwned(UniqueObjectId id)
	{
		bool changed;
		lock (stateLock)
		{
			changed = ownedObjectIds.Add(id);
		}

		if (changed)
		{
			NotifyStateChanged();
		}
	}

	/// <summary>
	/// UI-level mirror of the API's CanEditObject ownership rule: vanilla objects are locked for
	/// everyone, Admin/Curator may edit any non-vanilla object, otherwise the caller must own the
	/// object or be linked to one of its credited authors.
	/// </summary>
	public bool CanEditCloudObject(UniqueObjectId? id, IEnumerable<DtoAuthorEntry> authors, ObjectSource objectSource)
	{
		if (!IsSignedIn || objectSource is ObjectSource.LocomotionSteam or ObjectSource.LocomotionGoG)
		{
			return false;
		}

		if (IsAdmin || CanCurate)
		{
			return true;
		}

		if (CurrentUser?.LinkedAuthors is { Count: > 0 } linked
			&& authors.Any(a => linked.Any(la => la.Id == a.Id)))
		{
			return true;
		}

		return id.HasValue && IsOwnedObject(id.Value);
	}

	public void AttachApiClient(ApiClient client)
	{
		ArgumentNullException.ThrowIfNull(client);
		apiClient = client;
		lock (stateLock)
		{
			serverAddress = client.ServerAddress;
		}
	}

	/// <summary>Restores a stored session when it belongs to the currently configured server.</summary>
	public void Restore()
	{
		var stored = sessionStore.Load();
		if (stored is null)
		{
			return;
		}

		if (!ServerAddressesMatch(stored.ServerAddress, ServerAddress))
		{
			logger.LogInformation("Stored account session belongs to a different server; clearing it.");
			sessionStore.Clear();
			return;
		}

		if (string.IsNullOrWhiteSpace(stored.RefreshToken) && stored.AccessTokenExpiresAt <= timeProvider.GetUtcNow())
		{
			sessionStore.Clear();
			return;
		}

		lock (stateLock)
		{
			currentUser = stored.User;
			accessToken = stored.AccessToken;
			refreshToken = stored.RefreshToken;
			tokenType = string.IsNullOrWhiteSpace(stored.TokenType) ? "Bearer" : stored.TokenType;
			accessTokenExpiresAt = stored.AccessTokenExpiresAt;
			errorMessage = null;
			isSessionExpired = false;
		}

		NotifyStateChanged();
	}

	public async Task<bool> LoginAsync(string providerKey, CancellationToken cancellationToken = default)
	{
		if (IsBusy)
		{
			return false;
		}

		if (apiClient is null)
		{
			SetError("The Object Service client is not available.");
			return false;
		}

		SetBusy(true);
		ClearError();
		try
		{
			// Starting a new sign-in replaces any previous session; never reuse stale tokens.
			ClearSession(clearStored: true, expired: false, message: null);

			var loginService = new NativeLoginService(apiClient, logger, browserLauncher, timeProvider, loginTimeout);
			var result = await loginService.LoginAsync(providerKey, cancellationToken).ConfigureAwait(false);
			if (!result.Success || result.Response is null)
			{
				SetError(ToFriendlyLoginError(result.ErrorCode, result.ErrorMessage));
				return false;
			}

			var exchange = result.Response;
			ApplyTokenResponse(exchange.User, exchange.Tokens, expired: false, error: null);
			PersistSession();
			await RefreshOwnedObjectsAsync(cancellationToken).ConfigureAwait(false);
			NotifyStateChanged();
			return true;
		}
		finally
		{
			SetBusy(false);
		}
	}

	public Task LogoutAsync()
	{
		ClearSession(clearStored: true, expired: false, message: null);
		return Task.CompletedTask;
	}

	public async Task ForceRefreshUserAsync(CancellationToken cancellationToken = default)
	{
		if (apiClient is null || !IsSignedIn)
		{
			return;
		}

		try
		{
			var user = await apiClient.GetCurrentUserAsync(cancellationToken).ConfigureAwait(false);
			lock (stateLock)
			{
				currentUser = user;
			}

			PersistSession();
			NotifyStateChanged();
		}
		catch (ObjectServiceApiException ex) when (ex.IsUnauthorized)
		{
			MarkSessionExpired();
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			SetError("Unable to refresh account details from the Object Service.");
		}
	}

	public async Task RefreshOwnedObjectsAsync(CancellationToken cancellationToken = default)
	{
		if (apiClient is null || !IsSignedIn)
		{
			SetOwnedObjectIds([]);
			return;
		}

		try
		{
			var objects = await apiClient.ListMineObjectsAsync(cancellationToken).ConfigureAwait(false);
			SetOwnedObjectIds(objects.Select(o => o.Id));
		}
		catch (ObjectServiceApiException ex) when (ex.IsUnauthorized)
		{
			MarkSessionExpired();
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			logger.LogWarning("Unable to load the signed-in user's owned objects. Reason: {Reason}", ex.Message);
		}
	}

	public void SetOwnedObjectIds(IEnumerable<UniqueObjectId> ids)
	{
		lock (stateLock)
		{
			ownedObjectIds.Clear();
			foreach (var id in ids)
			{
				_ = ownedObjectIds.Add(id);
			}
		}

		NotifyStateChanged();
	}

	public async Task SwitchServerAsync(string newServerAddress)
	{
		if (ServerAddressesMatch(ServerAddress, newServerAddress))
		{
			return;
		}

		ClearSession(clearStored: true, expired: false, message: null);
		lock (stateLock)
		{
			serverAddress = newServerAddress;
		}

		apiClient?.SetServerAddress(newServerAddress);
		NotifyStateChanged();
		await Task.CompletedTask;
	}

	public void HandleUnauthorized()
	{
		if (IsSignedIn)
		{
			MarkSessionExpired();
		}
	}

	// ---- IApiSessionProvider ----

	public async Task<ApiSessionToken?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
	{
		ApiSessionToken? snapshot;
		string? refresh;
		lock (stateLock)
		{
			if (currentUser is null || string.IsNullOrEmpty(accessToken))
			{
				return null;
			}

			snapshot = new ApiSessionToken(accessToken, accessTokenExpiresAt);
			refresh = refreshToken;
		}

		if (snapshot.ExpiresAt > timeProvider.GetUtcNow() + RefreshSkew)
		{
			return snapshot;
		}

		if (!string.IsNullOrWhiteSpace(refresh))
		{
			return await RefreshAsync(snapshot.AccessToken, cancellationToken).ConfigureAwait(false);
		}

		MarkSessionExpired();
		return null;
	}

	public async Task<ApiSessionToken?> RefreshAsync(string failedAccessToken, CancellationToken cancellationToken = default)
	{
		await refreshLock.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			string? currentAccess;
			string? currentRefresh;
			DateTimeOffset expiresAt;
			lock (stateLock)
			{
				if (currentUser is null || string.IsNullOrEmpty(refreshToken))
				{
					return null;
				}

				currentAccess = accessToken;
				currentRefresh = refreshToken;
				expiresAt = accessTokenExpiresAt;
			}

			// Another request already refreshed while we waited for the lock.
			if (!string.Equals(currentAccess, failedAccessToken, StringComparison.Ordinal)
				&& expiresAt > timeProvider.GetUtcNow() + RefreshSkew)
			{
				return new ApiSessionToken(currentAccess!, expiresAt);
			}

			if (apiClient is null || string.IsNullOrWhiteSpace(currentRefresh))
			{
				return null;
			}

			try
			{
				var response = await apiClient.RefreshIdentityTokenAsync(currentRefresh, cancellationToken).ConfigureAwait(false);
				lock (stateLock)
				{
					accessToken = response.AccessToken;
					tokenType = string.IsNullOrWhiteSpace(response.TokenType) ? "Bearer" : response.TokenType;
					refreshToken = string.IsNullOrWhiteSpace(response.RefreshToken) ? currentRefresh : response.RefreshToken;
					var lifetime = response.ExpiresIn > 0 ? response.ExpiresIn : 3600;
					accessTokenExpiresAt = timeProvider.GetUtcNow().AddSeconds(lifetime);
				}

				PersistSession();
				NotifyStateChanged();
				var newExpiry = AccessTokenExpiresAt ?? timeProvider.GetUtcNow();
				return new ApiSessionToken(response.AccessToken, newExpiry);
			}
			catch (ObjectServiceApiException ex) when (ex.IsUnauthorized)
			{
				MarkSessionExpired();
				return null;
			}
			catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
			{
				logger.LogWarning("Unable to refresh the account session. Reason: {Reason}", ex.Message);
				SetError("Unable to refresh your session. Check your connection and try again.");
				return null;
			}
		}
		finally
		{
			_ = refreshLock.Release();
		}
	}

	// ---- internals ----

	void ApplyTokenResponse(DtoCurrentUser user, DtoIdentityTokenResponse tokens, bool expired, string? error)
	{
		var lifetime = tokens.ExpiresIn > 0 ? tokens.ExpiresIn : 3600;
		lock (stateLock)
		{
			currentUser = user;
			accessToken = tokens.AccessToken;
			refreshToken = tokens.RefreshToken;
			tokenType = string.IsNullOrWhiteSpace(tokens.TokenType) ? "Bearer" : tokens.TokenType;
			accessTokenExpiresAt = timeProvider.GetUtcNow().AddSeconds(lifetime);
			errorMessage = error;
			isSessionExpired = expired;
		}

		NotifyStateChanged();
	}

	void PersistSession()
	{
		StoredAccountSession? snapshot;
		lock (stateLock)
		{
			if (currentUser is null || string.IsNullOrEmpty(accessToken))
			{
				return;
			}

			snapshot = new StoredAccountSession(
				serverAddress,
				currentUser,
				tokenType,
				accessToken,
				refreshToken,
				accessTokenExpiresAt);
		}

		_ = sessionStore.Save(snapshot);
	}

	void ClearSession(bool clearStored, bool expired, string? message)
	{
		lock (stateLock)
		{
			currentUser = null;
			accessToken = string.Empty;
			refreshToken = null;
			accessTokenExpiresAt = default;
			errorMessage = message;
			isSessionExpired = expired;
			ownedObjectIds.Clear();
		}

		if (clearStored)
		{
			sessionStore.Clear();
		}

		NotifyStateChanged();
	}

	public void MarkSessionExpired(string? message = null)
	{
		ClearSession(clearStored: true, expired: true, message: message ?? "Your session has expired. Please sign in again.");
	}

	void SetBusy(bool value)
	{
		lock (stateLock)
		{
			isBusy = value;
		}

		NotifyStateChanged();
	}

	public void ClearError()
	{
		lock (stateLock)
		{
			errorMessage = null;
		}

		NotifyStateChanged();
	}

	public void SetError(string? message)
	{
		lock (stateLock)
		{
			errorMessage = message;
		}

		NotifyStateChanged();
	}

	void NotifyStateChanged()
	{
		lock (stateLock)
		{
			stateVersion++;
		}

		if (Application.Current is not null && !Dispatcher.UIThread.CheckAccess())
		{
			Dispatcher.UIThread.Post(RaiseAllPropertiesChanged);
			return;
		}

		RaiseAllPropertiesChanged();
	}

	void RaiseAllPropertiesChanged()
	{
		this.RaisePropertyChanged(nameof(StateVersion));
		this.RaisePropertyChanged(nameof(ServerAddress));
		this.RaisePropertyChanged(nameof(CurrentUser));
		this.RaisePropertyChanged(nameof(IsSignedIn));
		this.RaisePropertyChanged(nameof(IsGuest));
		this.RaisePropertyChanged(nameof(IsSessionExpired));
		this.RaisePropertyChanged(nameof(IsBusy));
		this.RaisePropertyChanged(nameof(ErrorMessage));
		this.RaisePropertyChanged(nameof(HasError));
		this.RaisePropertyChanged(nameof(AccessTokenExpiresAt));
		this.RaisePropertyChanged(nameof(DisplayName));
		this.RaisePropertyChanged(nameof(AccountButtonText));
		this.RaisePropertyChanged(nameof(StatusText));
		this.RaisePropertyChanged(nameof(SessionExpiryText));
		this.RaisePropertyChanged(nameof(RolesText));
		this.RaisePropertyChanged(nameof(PermissionsText));
		this.RaisePropertyChanged(nameof(LinkedAuthorsText));
		this.RaisePropertyChanged(nameof(IsAdmin));
		this.RaisePropertyChanged(nameof(CanCurate));
		this.RaisePropertyChanged(nameof(CanCreateObjectPacks));
		this.RaisePropertyChanged(nameof(CanModifyObjectPacks));
		this.RaisePropertyChanged(nameof(CanModifyScenarioPacks));
		this.RaisePropertyChanged(nameof(CanManageAuthors));
	}

	static string ToFriendlyLoginError(string? errorCode, string? errorMessage)
		=> errorCode switch
		{
			"access_denied" => "Sign-in was cancelled.",
			"oauth_failed" => "Unable to sign in with that provider. Please try again.",
			"missing_identity" => "The sign-in provider did not return an identity.",
			"account_error" => "Unable to access your account.",
			"provider_unavailable" => "That sign-in provider is not available on this server.",
			"invalid_server" => "The Object Service address is invalid. Check your server settings.",
			"timeout" => "Sign-in timed out. Please try again.",
			"cancelled" => "Sign-in was cancelled.",
			"exchange_failed" => string.IsNullOrWhiteSpace(errorMessage) ? "Unable to complete sign-in. Please try again." : errorMessage!,
			_ => string.IsNullOrWhiteSpace(errorMessage) ? "Unable to complete sign-in. Please try again." : errorMessage!,
		};

	public static bool ServerAddressesMatch(string? left, string? right)
	{
		if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
		{
			return string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
		}

		static string Normalize(string address)
		{
			if (Uri.TryCreate(address.Trim(), UriKind.Absolute, out var uri))
			{
				var path = uri.AbsolutePath.TrimEnd('/');
				return $"{uri.Scheme.ToLowerInvariant()}://{uri.Host.ToLowerInvariant()}:{uri.Port}{path}";
			}

			return address.Trim().TrimEnd('/').ToLowerInvariant();
		}

		return string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
	}
}
