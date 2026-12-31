using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.Extensions.Options;

namespace ObjectService.Web.Bff;

/// <summary>
/// Talks to the API's Identity endpoints on behalf of the browser and translates between the opaque
/// BFF session cookie and the API's bearer tokens. Cookie mutations happen during an HTTP request
/// (static SSR forms, minimal endpoints or middleware), never from an interactive circuit.
/// </summary>
public sealed class BffAccountService(
	HttpClient httpClient,
	BffSessionStore sessionStore,
	BffSessionAccessor sessionAccessor,
	IHttpContextAccessor httpContextAccessor,
	IOptions<BffClientOptions> bffClientOptions)
{
	private const string IdentityPrefix = Routes.Prefix + Routes.Identity;

	/// <summary>
	/// Exchanges the one-time OAuth handoff code issued by the API callback for an API token pair using
	/// the confidential BFF client credentials, then creates a fresh opaque BFF session. Any existing
	/// browser session is discarded first so a pre-existing session cannot be fixated onto the new user.
	/// </summary>
	public async Task<BffSession> ExchangeExternalCodeAsync(string code, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(code))
		{
			throw new ApiException(HttpStatusCode.BadRequest, "The sign-in code is missing.");
		}

		var client = bffClientOptions.Value;
		var credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{client.Id}:{client.Secret}"));
		using var request = new HttpRequestMessage(HttpMethod.Post, Routes.Prefix + Routes.IdentityExternalExchange)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest(code), options: JsonDefaults.Web),
		};
		request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

		using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
		var exchange = await ReadJsonAsync<DtoExternalExchangeResponse>(response, cancellationToken);
		if (exchange?.User is null || exchange.Tokens is null || string.IsNullOrEmpty(exchange.Tokens.AccessToken))
		{
			throw new ApiException(HttpStatusCode.BadGateway, "The API returned an invalid sign-in response.");
		}

		RemoveExistingSession();
		var token = new TokenResponse(
			exchange.Tokens.TokenType,
			exchange.Tokens.AccessToken,
			exchange.Tokens.ExpiresIn,
			exchange.Tokens.RefreshToken);
		return CreateSession(exchange.User, token);
	}

	public async Task<BffSession> LoginAsync(string email, string password, CancellationToken cancellationToken = default)
	{
		using var response = await httpClient.PostAsJsonAsync(
			$"{Routes.Prefix}{Routes.IdentityLogin}?useCookies=false",
			new LoginRequest(email.Trim(), password),
			JsonDefaults.Web,
			cancellationToken);

		await EnsureSuccessAsync(response, cancellationToken);
		var token = await ReadJsonAsync<TokenResponse>(response, cancellationToken);
		var user = await GetCurrentUserAsync(token.AccessToken, cancellationToken);
		return CreateSession(user, token);
	}

	public async Task<BffSession> DevLoginAsync(CancellationToken cancellationToken = default)
	{
		using var response = await httpClient.PostAsync(Routes.Prefix + Routes.IdentityDevLogin, content: null, cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);

		var token = await TryReadDevLoginTokenAsync(response, cancellationToken);
		if (token is null)
		{
			throw new ApiException(HttpStatusCode.Unauthorized, "The API did not return a development access token.");
		}

		var user = await GetCurrentUserAsync(token.AccessToken, cancellationToken);
		return CreateSession(user, token);
	}

	public async Task RegisterAsync(string email, string userName, string password, CancellationToken cancellationToken = default)
	{
		using var response = await httpClient.PostAsJsonAsync(
			Routes.Prefix + Routes.IdentityRegister,
			new RegisterRequest(email.Trim(), userName.Trim(), password),
			JsonDefaults.Web,
			cancellationToken);

		await EnsureSuccessAsync(response, cancellationToken);
	}

	public async Task ForgotPasswordAsync(string email, CancellationToken cancellationToken = default)
	{
		using var response = await httpClient.PostAsJsonAsync(
			Routes.Prefix + Routes.IdentityForgotPassword,
			new ForgotPasswordRequest(email.Trim()),
			JsonDefaults.Web,
			cancellationToken);

		await EnsureSuccessAsync(response, cancellationToken);
	}

	public async Task ResetPasswordAsync(string email, string resetCode, string newPassword, CancellationToken cancellationToken = default)
	{
		using var response = await httpClient.PostAsJsonAsync(
			Routes.Prefix + Routes.IdentityResetPassword,
			new ResetPasswordRequest(email.Trim(), resetCode, newPassword),
			JsonDefaults.Web,
			cancellationToken);

		await EnsureSuccessAsync(response, cancellationToken);
	}

	public async Task ResendConfirmationAsync(string email, CancellationToken cancellationToken = default)
	{
		using var response = await httpClient.PostAsJsonAsync(
			Routes.Prefix + Routes.IdentityResendConfirmationEmail,
			new ResendConfirmationEmailRequest(email.Trim()),
			JsonDefaults.Web,
			cancellationToken);

		await EnsureSuccessAsync(response, cancellationToken);
	}

	public async Task ConfirmEmailAsync(string userId, string code, string? changedEmail, CancellationToken cancellationToken = default)
	{
		var query = $"userId={Uri.EscapeDataString(userId)}&code={Uri.EscapeDataString(code)}";
		if (!string.IsNullOrEmpty(changedEmail))
		{
			query += $"&changedEmail={Uri.EscapeDataString(changedEmail)}";
		}

		using var response = await httpClient.GetAsync($"{Routes.Prefix}{Routes.IdentityConfirmEmail}?{query}", cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
	}

	public void SignOut()
	{
		var context = httpContextAccessor.HttpContext;
		if (context is null)
		{
			return;
		}

		var sessionId = context.User.FindFirstValue(BffClaimTypes.SessionId)
			?? context.Request.Cookies[BffAuthenticationDefaults.SessionCookieName];
		if (!string.IsNullOrEmpty(sessionId))
		{
			sessionStore.Remove(sessionId);
		}

		context.Response.Cookies.Delete(BffAuthenticationDefaults.SessionCookieName, new CookieOptions
		{
			Path = "/",
			HttpOnly = true,
			SameSite = SameSiteMode.Lax,
			Secure = context.Request.IsHttps,
		});
	}

	/// <summary>
	/// Revokes a specific session and clears the browser cookie. Used when a freshly created session must
	/// be rejected (e.g. a non-admin sign-in during frontend read-only mode) before the cookie is used.
	/// </summary>
	public void RevokeSession(BffSession session)
		=> RemoveSessionAndCookie(session.Id);

	public async Task DeleteOwnAccountAsync(CancellationToken cancellationToken = default)
	{
		var session = await GetRequiredSessionAsync(cancellationToken);
		using var response = await SendAuthenticatedAsync(session, () => new HttpRequestMessage(HttpMethod.Delete, Routes.Prefix + Routes.IdentityManageAccount), cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
		RemoveSessionAndCookie(session.Id);
	}

	public async Task<string> UpdateDisplayNameAsync(string displayName, CancellationToken cancellationToken = default)
	{
		var session = await GetRequiredSessionAsync(cancellationToken);
		using var response = await SendAuthenticatedAsync(
			session,
			() => new HttpRequestMessage(HttpMethod.Put, Routes.Prefix + Routes.IdentityManageProfile)
			{
				Content = JsonContent.Create(new DtoUserEntry(session.User.Id, displayName), options: JsonDefaults.Web),
			},
			cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
		var updated = await ReadJsonAsync<DtoUserEntry>(response, cancellationToken);
		session.User = session.User with { UserName = updated.UserName };
		return updated.UserName;
	}

	public async Task<InfoResponse> GetInfoAsync(CancellationToken cancellationToken = default)
	{
		var session = await GetRequiredSessionAsync(cancellationToken);
		using var response = await SendAuthenticatedAsync(session, () => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.IdentityManageInfo), cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
		return await ReadJsonAsync<InfoResponse>(response, cancellationToken);
	}

	public async Task<InfoResponse> ChangeInfoAsync(InfoRequest request, CancellationToken cancellationToken = default)
	{
		var session = await GetRequiredSessionAsync(cancellationToken);
		using var response = await SendAuthenticatedAsync(
			session,
			() => new HttpRequestMessage(HttpMethod.Post, Routes.Prefix + Routes.IdentityManageInfo)
			{
				Content = JsonContent.Create(request, options: JsonDefaults.Web),
			},
			cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
		return await ReadJsonAsync<InfoResponse>(response, cancellationToken);
	}

	/// <summary>
	/// Refreshes the session's API access token once. Callers pass the token that just failed so that
	/// concurrent requests only perform a single refresh and reuse its result.
	/// </summary>
	public async Task<bool> TryRefreshAsync(BffSession session, string failedAccessToken, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrEmpty(session.RefreshToken))
		{
			return false;
		}

		await session.RefreshLock.WaitAsync(cancellationToken);
		try
		{
			if (session.AccessToken != failedAccessToken && session.AccessTokenExpiresAt > DateTimeOffset.UtcNow)
			{
				return true;
			}

			if (string.IsNullOrEmpty(session.RefreshToken))
			{
				return false;
			}

			using var response = await httpClient.PostAsJsonAsync(
				Routes.Prefix + Routes.IdentityRefresh,
				new RefreshRequest(session.RefreshToken),
				JsonDefaults.Web,
				cancellationToken);

			if (!response.IsSuccessStatusCode)
			{
				return false;
			}

			var token = await ReadJsonAsync<TokenResponse>(response, cancellationToken);
			session.AccessToken = token.AccessToken;
			session.RefreshToken = token.RefreshToken ?? session.RefreshToken;
			session.AccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn <= 0 ? 3600 : token.ExpiresIn);

			try
			{
				var user = await GetCurrentUserAsync(token.AccessToken, cancellationToken);
				session.User = user;
			}
			catch (ApiException)
			{
				// Keep the previous user snapshot when the profile refresh fails; the token itself is valid.
			}

			return true;
		}
		finally
		{
			session.RefreshLock.Release();
		}
	}

	private async Task<BffSession> GetRequiredSessionAsync(CancellationToken cancellationToken)
		=> await sessionAccessor.GetSessionAsync(cancellationToken)
			?? throw new ApiException(HttpStatusCode.Unauthorized, "You must be signed in to perform this action.");

	private async Task<DtoCurrentUser> GetCurrentUserAsync(string accessToken, CancellationToken cancellationToken)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.IdentityManageMe);
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
		await EnsureSuccessAsync(response, cancellationToken);
		return await ReadJsonAsync<DtoCurrentUser>(response, cancellationToken);
	}

	private async Task<HttpResponseMessage> SendAuthenticatedAsync(
		BffSession session,
		Func<HttpRequestMessage> requestFactory,
		CancellationToken cancellationToken)
	{
		var failedAccessToken = session.AccessToken;
		var response = await SendOnceAsync(requestFactory, failedAccessToken, cancellationToken);
		if (response.StatusCode == HttpStatusCode.Unauthorized)
		{
			response.Dispose();
			if (await TryRefreshAsync(session, failedAccessToken, cancellationToken))
			{
				response = await SendOnceAsync(requestFactory, session.AccessToken, cancellationToken);
			}
			else
			{
				response = await SendOnceAsync(requestFactory, failedAccessToken, cancellationToken);
			}
		}

		return response;
	}

	private async Task<HttpResponseMessage> SendOnceAsync(
		Func<HttpRequestMessage> requestFactory,
		string accessToken,
		CancellationToken cancellationToken)
	{
		var request = requestFactory();
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
	}

	private BffSession CreateSession(DtoCurrentUser user, TokenResponse token)
	{
		var session = sessionStore.Create(user, token);
		var context = httpContextAccessor.HttpContext
			?? throw new InvalidOperationException("A BFF session can only be created during an HTTP request.");

		context.Response.Cookies.Append(
			BffAuthenticationDefaults.SessionCookieName,
			session.Id,
			new CookieOptions
			{
				HttpOnly = true,
				SameSite = SameSiteMode.Lax,
				Secure = context.Request.IsHttps,
				Path = "/",
				MaxAge = BffAuthenticationDefaults.SessionLifetime,
				IsEssential = true,
			});

		return session;
	}

	private void RemoveExistingSession()
	{
		var context = httpContextAccessor.HttpContext;
		if (context is null)
		{
			return;
		}

		var sessionId = context.User.FindFirstValue(BffClaimTypes.SessionId)
			?? context.Request.Cookies[BffAuthenticationDefaults.SessionCookieName];
		if (!string.IsNullOrEmpty(sessionId))
		{
			sessionStore.Remove(sessionId);
		}
	}

	private void RemoveSessionAndCookie(string sessionId)
	{
		sessionStore.Remove(sessionId);
		var context = httpContextAccessor.HttpContext;
		if (context is null)
		{
			return;
		}

		context.Response.Cookies.Delete(BffAuthenticationDefaults.SessionCookieName, new CookieOptions
		{
			Path = "/",
			HttpOnly = true,
			SameSite = SameSiteMode.Lax,
			Secure = context.Request.IsHttps,
		});
	}

	private static async Task<TokenResponse?> TryReadDevLoginTokenAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		var body = await response.Content.ReadAsStringAsync(cancellationToken);
		if (!string.IsNullOrWhiteSpace(body))
		{
			try
			{
				var token = JsonSerializer.Deserialize<TokenResponse>(body, JsonDefaults.Web);
				if (token is not null && !string.IsNullOrEmpty(token.AccessToken))
				{
					return token;
				}
			}
			catch (JsonException)
			{
				// Not a token body; try the Authorization header below.
			}
		}

		if (response.Headers.TryGetValues("Authorization", out var authValues))
		{
			var headerValue = authValues.FirstOrDefault();
			if (!string.IsNullOrEmpty(headerValue))
			{
				var spaceIndex = headerValue.IndexOf(' ');
				if (spaceIndex > 0 && spaceIndex < headerValue.Length - 1)
				{
					return new TokenResponse(headerValue[..spaceIndex], headerValue[(spaceIndex + 1)..], 3600, null);
				}
			}
		}

		return null;
	}

	private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (!response.IsSuccessStatusCode)
		{
			throw await ApiException.FromResponseAsync(response, cancellationToken);
		}
	}

	private static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
		=> await response.Content.ReadFromJsonAsync<T>(JsonDefaults.Web, cancellationToken)
			?? throw new ApiException(HttpStatusCode.BadGateway, "The API returned an empty or invalid response.");
}