using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using ObjectService.Services;
using System.Security.Claims;

namespace ObjectService.Identity.ExternalAuth;

/// <summary>
/// Terminal handlers for the OAuth handler events. They never sign in to the external cookie scheme:
/// a successful login issues a single-use hashed handoff code and redirects to the fixed BFF callback,
/// while link completions redirect back to the account management page. All failures are collapsed to
/// generic error codes so provider detail is never reflected to the browser.
/// </summary>
public static class ExternalAuthCallbackHandler
{
	public static async Task HandleTicketReceivedAsync(TicketReceivedContext context)
	{
		// Stop the default remote handler from signing in to the external cookie scheme.
		context.HandleResponse();

		var http = context.HttpContext;
		var services = http.RequestServices;
		var bff = services.GetRequiredService<IBffClientAuthenticator>();
		var registry = services.GetRequiredService<IExternalAuthProviderRegistry>();
		var identityProvider = registry.FindByScheme(context.Scheme.Name);
		var properties = context.Properties;
		var isLink = string.Equals(
			GetItem(properties, ExternalAuthConstants.PurposeItem),
			ExternalAuthConstants.LinkFlow,
			StringComparison.Ordinal);
		var isNative = string.Equals(
			GetItem(properties, ExternalAuthConstants.FlowModeItem),
			ExternalAuthConstants.NativeFlow,
			StringComparison.Ordinal);
		if (identityProvider is null || (!isNative && !bff.IsConfigured))
		{
			http.Response.StatusCode = StatusCodes.Status400BadRequest;
			return;
		}

		var descriptor = identityProvider.Descriptor;

		var identity = identityProvider.ReadIdentity(context.Principal ?? new ClaimsPrincipal());
		if (identity is null)
		{
			RedirectFailure(http, bff, properties, isLink, isNative, "missing_identity");
			return;
		}

		var loginService = services.GetRequiredService<IExternalLoginService>();
		var ct = http.RequestAborted;

		if (isLink)
		{
			var userIdText = GetItem(properties, ExternalAuthConstants.UserIdItem);
			if (!ulong.TryParse(userIdText, out var userId))
			{
				RedirectFailure(http, bff, properties, isLink: true, isNative: false, "failed");
				return;
			}

			var linkResult = await loginService.LinkAsync(userId, identity, ct);
			var queryKey = linkResult.Succeeded ? ExternalAuthConstants.LinkedQueryKey : ExternalAuthConstants.LinkErrorQueryKey;
			var queryValue = linkResult.Succeeded
				? descriptor.Key
				: linkResult.Outcome == ExternalLoginOutcome.AlreadyLinked ? "linked" : "failed";
			Redirect(http, QueryHelpers.AddQueryString(bff.ManageUri, queryKey, queryValue));
			return;
		}

		// While the frontend is read-only, only existing linked users may sign in: do not provision new
		// accounts through OAuth. The BFF still rejects non-administrators after sign-in, so linked
		// administrators can always get back in to turn read-only mode off.
		var settings = services.GetRequiredService<IServerSettingsService>();
		var frontendReadOnly = (await settings.GetAsync(ct)).FrontendReadOnly;
		var loginResult = await loginService.FindOrProvisionUserAsync(identity, allowProvisioning: !frontendReadOnly, ct);
		if (!loginResult.Succeeded || loginResult.User is null)
		{
			var error = loginResult.Outcome == ExternalLoginOutcome.ProvisioningDisabled
				? "readonly_admin_only"
				: "account_error";
			RedirectFailure(http, bff, properties, isLink: false, isNative, error);
			return;
		}

		var handoff = services.GetRequiredService<IHandoffCodeService>();
		if (isNative)
		{
			if (!TryGetNativeFlow(properties, out var redirectUri, out var codeChallenge, out var codeChallengeMethod, out var state))
			{
				http.Response.StatusCode = StatusCodes.Status400BadRequest;
				return;
			}

			var nativeCode = await handoff.IssueAsync(
				loginResult.User.Id,
				ExternalAuthConstants.NativeLoginPurpose,
				ExternalAuthConstants.NativeClientId,
				redirectUri,
				ct,
				codeChallenge,
				codeChallengeMethod);
			Redirect(http, QueryHelpers.AddQueryString(redirectUri, new Dictionary<string, string?>
			{
				["code"] = nativeCode,
				["state"] = state,
			}));
			return;
		}

		var code = await handoff.IssueAsync(loginResult.User.Id, ExternalAuthConstants.LoginFlow, bff.ClientId, bff.CallbackUri, ct);
		Redirect(http, QueryHelpers.AddQueryString(bff.CallbackUri, "code", code));
	}

	public static Task HandleRemoteFailureAsync(RemoteFailureContext context)
	{
		context.HandleResponse();
		HandleError(context.HttpContext, context.Properties, "oauth_failed");
		return Task.CompletedTask;
	}

	public static Task HandleAccessDeniedAsync(AccessDeniedContext context)
	{
		context.HandleResponse();
		HandleError(context.HttpContext, context.Properties, "access_denied");
		return Task.CompletedTask;
	}

	private static void HandleError(HttpContext http, AuthenticationProperties? properties, string error)
	{
		var bff = http.RequestServices.GetRequiredService<IBffClientAuthenticator>();
		var isLink = string.Equals(
			GetItem(properties, ExternalAuthConstants.PurposeItem),
			ExternalAuthConstants.LinkFlow,
			StringComparison.Ordinal);
		var isNative = string.Equals(
			GetItem(properties, ExternalAuthConstants.FlowModeItem),
			ExternalAuthConstants.NativeFlow,
			StringComparison.Ordinal);

		if (isNative)
		{
			RedirectFailure(http, bff, properties, isLink, isNative: true, isLink ? "failed" : error);
			return;
		}

		if (!bff.IsConfigured)
		{
			http.Response.StatusCode = StatusCodes.Status400BadRequest;
			return;
		}

		RedirectFailure(http, bff, properties, isLink, isNative: false, isLink ? "failed" : error);
	}

	private static string? GetItem(AuthenticationProperties? properties, string key) =>
		properties is not null && properties.Items.TryGetValue(key, out var value) ? value : null;

	private static bool TryGetNativeFlow(
		AuthenticationProperties? properties,
		out string redirectUri,
		out string codeChallenge,
		out string codeChallengeMethod,
		out string state)
	{
		redirectUri = string.Empty;
		codeChallenge = string.Empty;
		codeChallengeMethod = string.Empty;
		state = string.Empty;

		var candidateRedirect = GetItem(properties, ExternalAuthConstants.RedirectUriItem);
		var candidateChallenge = GetItem(properties, ExternalAuthConstants.CodeChallengeItem);
		var candidateMethod = GetItem(properties, ExternalAuthConstants.CodeChallengeMethodItem);
		var candidateState = GetItem(properties, ExternalAuthConstants.NativeStateItem);
		if (!NativeAuthFlow.IsValidLoopbackRedirectUri(candidateRedirect, out _)
			|| !NativeAuthFlow.IsValidPkceChallenge(candidateChallenge)
			|| !string.Equals(candidateMethod, NativeAuthFlow.PkceMethodS256, StringComparison.Ordinal)
			|| !NativeAuthFlow.IsValidState(candidateState))
		{
			return false;
		}

		redirectUri = candidateRedirect!;
		codeChallenge = candidateChallenge!;
		codeChallengeMethod = candidateMethod!;
		state = candidateState!;
		return true;
	}

	private static void RedirectFailure(
		HttpContext http,
		IBffClientAuthenticator bff,
		AuthenticationProperties? properties,
		bool isLink,
		bool isNative,
		string error)
	{
		if (isNative)
		{
			if (!TryGetNativeFlow(properties, out var redirectUri, out _, out _, out var state))
			{
				http.Response.StatusCode = StatusCodes.Status400BadRequest;
				return;
			}

			Redirect(http, QueryHelpers.AddQueryString(redirectUri, new Dictionary<string, string?>
			{
				[ExternalAuthConstants.ErrorQueryKey] = error,
				["state"] = state,
			}));
			return;
		}

		var url = isLink
			? QueryHelpers.AddQueryString(bff.ManageUri, ExternalAuthConstants.LinkErrorQueryKey, error)
			: QueryHelpers.AddQueryString(bff.CallbackUri, ExternalAuthConstants.ErrorQueryKey, error);
		Redirect(http, url);
	}

	private static void Redirect(HttpContext http, string location)
	{
		http.Response.Headers.CacheControl = "no-store";
		http.Response.Headers.Pragma = "no-cache";
		http.Response.Redirect(location);
	}
}