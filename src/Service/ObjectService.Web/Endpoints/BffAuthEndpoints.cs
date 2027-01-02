using System.Net;
using Definitions.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Endpoints;

/// <summary>
/// BFF endpoints that drive the OAuth2 sign-in handoff with the API: start endpoints redirect the browser
/// to the API challenge, the callback exchanges the one-time handoff code for the opaque BFF session, and
/// the account endpoints proxy connected-provider management and the GDPR export.
/// </summary>
public static class BffAuthEndpoints
{
	public const string LoginPath = "/account/login";
	public const string ManagePath = "/account/manage";
	private const string DefaultReturnUrl = ManagePath;

	public static void Map(WebApplication app)
	{
		_ = app.MapPost("/bff/auth/{provider}/start", StartLoginAsync).AllowAnonymous();
		_ = app.MapGet("/bff/auth/callback", CallbackAsync).AllowAnonymous();
		_ = app.MapPost("/bff/auth/{provider}/link/start", StartLinkAsync).RequireAuthorization();
		_ = app.MapPost("/bff/account/providers/{provider}/unlink", UnlinkProviderAsync).RequireAuthorization();
		_ = app.MapGet("/bff/account/export", ExportAsync).RequireAuthorization();
	}

	private static async Task<IResult> StartLoginAsync(
		string provider,
		HttpContext context,
		IAntiforgery antiforgery,
		IOptions<BffPublicOptions> publicOptions)
	{
		if (!await ProxyEndpoints.ValidateAntiforgeryAsync(context, antiforgery))
		{
			return Results.BadRequest();
		}

		context.Response.Headers.CacheControl = "no-store";
		if (!BffOAuthState.IsValidProvider(provider))
		{
			return Results.BadRequest();
		}

		var apiBase = GetApiBase(publicOptions, context);
		if (apiBase is null)
		{
			return Results.LocalRedirect($"{LoginPath}?error=oauth_failed");
		}

		var returnUrl = DefaultReturnUrl;
		if (context.Request.HasFormContentType)
		{
			var form = await context.Request.ReadFormAsync(context.RequestAborted);
			var candidate = ProxyEndpoints.GetLocalUrl(form["returnUrl"].ToString(), DefaultReturnUrl);
			if (BffOAuthState.IsLocalUrl(candidate))
			{
				returnUrl = candidate;
			}
		}

		var state = BffOAuthState.Create(provider, returnUrl, DateTimeOffset.UtcNow);
		context.Response.Cookies.Append(BffOAuthState.CookieName, state.Encode(), BuildStateCookieOptions(context));
		return Results.Redirect(apiBase + BuildChallengePath(provider));
	}

	private static async Task<IResult> CallbackAsync(
		HttpContext context,
		BffAccountService accounts,
		ObjectServiceApiClient api)
	{
		context.Response.Headers.CacheControl = "no-store";
		var stateCookie = context.Request.Cookies[BffOAuthState.CookieName];
		context.Response.Cookies.Delete(BffOAuthState.CookieName, BuildStateCookieOptions(context));

		var state = BffOAuthState.TryDecode(stateCookie, DateTimeOffset.UtcNow);
		if (state is null)
		{
			return Results.LocalRedirect($"{LoginPath}?error=oauth_failed");
		}

		var error = context.Request.Query["error"].ToString();
		if (!string.IsNullOrEmpty(error))
		{
			var errorCode = error switch
			{
				"access_denied" => "access_denied",
				"readonly_admin_only" => "readonly_admin_only",
				_ => "oauth_failed",
			};
			return Results.LocalRedirect($"{LoginPath}?error={errorCode}");
		}

		var handoffCode = context.Request.Query["code"].ToString();
		if (string.IsNullOrEmpty(handoffCode))
		{
			return Results.LocalRedirect($"{LoginPath}?error=oauth_failed");
		}

		BffSession session;
		try
		{
			session = await accounts.ExchangeExternalCodeAsync(handoffCode, context.RequestAborted);
		}
		catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException)
		{
			return Results.LocalRedirect($"{LoginPath}?error=oauth_failed");
		}

		try
		{
			var status = await api.GetServerStatusAsync(context.RequestAborted);
			if (status.FrontendReadOnly && !session.User.Roles.Contains(WebPermissions.AdminRole, StringComparer.Ordinal))
			{
				accounts.RevokeSession(session);
				return Results.LocalRedirect($"{LoginPath}?error=readonly_admin_only");
			}
		}
		catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException)
		{
			if (!session.User.Roles.Contains(WebPermissions.AdminRole, StringComparer.Ordinal))
			{
				accounts.RevokeSession(session);
				return Results.LocalRedirect($"{LoginPath}?error=oauth_failed");
			}
		}

		return Results.LocalRedirect(ProxyEndpoints.GetLocalUrl(state.ReturnUrl, DefaultReturnUrl));
	}

	private static async Task<IResult> StartLinkAsync(
		string provider,
		HttpContext context,
		IAntiforgery antiforgery,
		ObjectServiceApiClient api,
		IOptions<BffPublicOptions> publicOptions)
	{
		if (!await ProxyEndpoints.ValidateAntiforgeryAsync(context, antiforgery))
		{
			return Results.BadRequest();
		}

		context.Response.Headers.CacheControl = "no-store";
		var apiBase = GetApiBase(publicOptions, context);
		if (!BffOAuthState.IsValidProvider(provider) || apiBase is null)
		{
			return Results.LocalRedirect($"{ManagePath}?linkError=failed");
		}

		try
		{
			var challenge = await api.CreateExternalLinkChallengeAsync(provider, context.RequestAborted);
			if (!IsRootRelativePath(challenge.ChallengeUrl))
			{
				return Results.LocalRedirect($"{ManagePath}?linkError=failed");
			}

			return Results.Redirect(apiBase + challenge.ChallengeUrl);
		}
		catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException)
		{
			return Results.LocalRedirect($"{ManagePath}?linkError=failed");
		}
	}

	private static async Task<IResult> UnlinkProviderAsync(
		string provider,
		HttpContext context,
		IAntiforgery antiforgery,
		ObjectServiceApiClient api)
	{
		if (!await ProxyEndpoints.ValidateAntiforgeryAsync(context, antiforgery))
		{
			return Results.BadRequest();
		}

		context.Response.Headers.CacheControl = "no-store";
		if (!BffOAuthState.IsValidProvider(provider))
		{
			return Results.BadRequest();
		}

		try
		{
			if (await api.UnlinkExternalProviderAsync(provider, context.RequestAborted))
			{
				SetFlash(context, "Sign-in method disconnected.", isError: false);
			}
			else
			{
				SetFlash(context, "That sign-in method is not available.", isError: true);
			}
		}
		catch (ApiException ex) when (ex.StatusCode == HttpStatusCode.Conflict)
		{
			SetFlash(context, "You cannot disconnect your only sign-in method.", isError: true);
		}
		catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException)
		{
			SetFlash(context, "Unable to disconnect that sign-in method.", isError: true);
		}

		return Results.LocalRedirect(ManagePath);
	}

	private static async Task<IResult> ExportAsync(HttpContext context, ObjectServiceApiClient api)
	{
		context.Response.Headers.CacheControl = "no-store";
		try
		{
			using var response = await api.GetAccountExportAsync(context.RequestAborted);
			if (!response.IsSuccessStatusCode)
			{
				throw await ApiException.FromResponseAsync(response, context.RequestAborted);
			}

			var bytes = await response.Content.ReadAsByteArrayAsync(context.RequestAborted);
			var disposition = response.Content.Headers.ContentDisposition;
			var fileName = disposition?.FileNameStar ?? disposition?.FileName?.Trim('"');
			if (string.IsNullOrWhiteSpace(fileName))
			{
				fileName = $"openloco-account-export-{DateTime.UtcNow:yyyyMMdd}.json";
			}

			context.Response.Headers.XContentTypeOptions = "nosniff";
			return Results.File(bytes, "application/json", fileName);
		}
		catch (Exception ex) when (ex is ApiException or HttpRequestException or TaskCanceledException)
		{
			return ProxyEndpoints.ToProblem(ex);
		}
	}

	private static string BuildChallengePath(string provider)
		=> $"{Routes.Prefix}{Routes.IdentityExternal}/{provider}{Routes.Challenge}";

	private static string? GetApiBase(IOptions<BffPublicOptions> publicOptions, HttpContext context)
	{
		var apiBase = publicOptions.Value.ApiPublicBaseUrl.Trim().TrimEnd('/');
		if (string.IsNullOrEmpty(apiBase) || !Uri.TryCreate(apiBase, UriKind.Absolute, out var uri))
		{
			return null;
		}

		if (uri.Scheme == Uri.UriSchemeHttps)
		{
			return apiBase;
		}

		var environment = context.RequestServices.GetRequiredService<IHostEnvironment>();
		return environment.IsDevelopment() && uri.Scheme == Uri.UriSchemeHttp ? apiBase : null;
	}

	private static bool IsRootRelativePath(string? url)
		=> !string.IsNullOrEmpty(url)
			&& url[0] == '/'
			&& !url.StartsWith("//", StringComparison.Ordinal)
			&& !url.StartsWith("/\\", StringComparison.Ordinal)
			&& !url.Contains('\\');

	private static CookieOptions BuildStateCookieOptions(HttpContext context)
		=> new()
		{
			HttpOnly = true,
			SameSite = SameSiteMode.Lax,
			Secure = context.Request.IsHttps,
			Path = "/",
			MaxAge = BffOAuthState.Lifetime,
			IsEssential = true,
		};

	private static void SetFlash(HttpContext context, string message, bool isError)
	{
		var payload = (isError ? "e:" : "s:") + message;
		context.Response.Cookies.Append(IdentityRedirectManager.StatusCookieName, payload, new CookieOptions
		{
			Path = "/",
			SameSite = SameSiteMode.Strict,
			HttpOnly = true,
			IsEssential = true,
			MaxAge = TimeSpan.FromSeconds(30),
			Secure = context.Request.IsHttps,
		});
	}
}