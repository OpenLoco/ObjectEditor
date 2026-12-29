using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using ObjectService.Identity.ExternalAuth;
using System.Globalization;
using System.Security.Claims;

namespace ObjectService.RouteHandlers;

/// <summary>
/// External OAuth2 sign-in routes: the public provider list, the challenge/link entry points, the
/// BFF-only handoff exchange and the signed-in user's connected sign-in method management. All routes
/// live under <c>/v2/identity</c>; only the provider list, challenge and exchange are anonymous (and
/// the exchange additionally requires the confidential BFF client credentials).
/// </summary>
public static class ExternalAuthRouteHandler
{
	public static void MapRoutes(IEndpointRouteBuilder identityGroup)
	{
		var external = identityGroup.MapGroup(Routes.External);

		_ = external.MapGet(Routes.Providers, GetProviders).AllowAnonymous();
		_ = external.MapGet("/{provider}/challenge", ChallengeAsync).AllowAnonymous();
		_ = external.MapPost("/{provider}/link", CreateLinkChallengeAsync).RequireAuthorization();
		_ = external.MapPost(Routes.Exchange, ExchangeAsync).AllowAnonymous();

		var manage = identityGroup.MapGroup(Routes.Manage).RequireAuthorization();
		_ = manage.MapGet(Routes.Providers, GetAccountProvidersAsync);
		_ = manage.MapPost($"{Routes.Providers}/{{provider}}/link", CreateLinkChallengeAsync);
		_ = manage.MapDelete($"{Routes.Providers}/{{provider}}", UnlinkAsync);
	}

	static IResult GetProviders(HttpContext http, IExternalAuthProviderRegistry registry)
	{
		SetNoStore(http);
		var providers = registry.Providers
			.Select(p => new DtoExternalProviderDescriptor(p.Key, p.DisplayName))
			.ToArray();
		return Results.Ok(providers);
	}

	static async Task<IResult> ChallengeAsync(
		string provider,
		string? ticket,
		[FromQuery(Name = "redirect_uri")] string? redirectUri,
		[FromQuery(Name = "code_challenge")] string? codeChallenge,
		[FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
		[FromQuery] string? state,
		HttpContext http,
		IExternalAuthProviderRegistry registry,
		IBffClientAuthenticator bff,
		IHandoffCodeService handoff,
		CancellationToken ct)
	{
		SetNoStore(http);
		var descriptor = registry.Find(provider);
		if (descriptor is null)
		{
			return Results.NotFound();
		}

		if (NativeAuthFlow.IsNativeChallenge(redirectUri, codeChallenge, codeChallengeMethod, state))
		{
			if (!string.IsNullOrEmpty(ticket))
			{
				return Results.Problem("Invalid native sign-in request.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (!NativeAuthFlow.IsValidLoopbackRedirectUri(redirectUri, out _))
			{
				return Results.Problem("Invalid redirect_uri.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (!NativeAuthFlow.IsValidPkceChallenge(codeChallenge)
				|| !string.Equals(codeChallengeMethod, NativeAuthFlow.PkceMethodS256, StringComparison.Ordinal))
			{
				return Results.Problem("PKCE S256 is required.", statusCode: StatusCodes.Status400BadRequest);
			}

			if (!NativeAuthFlow.IsValidState(state))
			{
				return Results.Problem("Invalid state.", statusCode: StatusCodes.Status400BadRequest);
			}

			var nativeProperties = new AuthenticationProperties();
			nativeProperties.Items[ExternalAuthConstants.FlowModeItem] = ExternalAuthConstants.NativeFlow;
			nativeProperties.Items[ExternalAuthConstants.RedirectUriItem] = redirectUri!;
			nativeProperties.Items[ExternalAuthConstants.CodeChallengeItem] = codeChallenge!;
			nativeProperties.Items[ExternalAuthConstants.CodeChallengeMethodItem] = NativeAuthFlow.PkceMethodS256;
			nativeProperties.Items[ExternalAuthConstants.NativeStateItem] = state!;

			await http.ChallengeAsync(descriptor.Scheme, nativeProperties);
			return Results.Empty;
		}

		if (!bff.IsConfigured)
		{
			return Results.Problem("External sign-in is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
		}

		var properties = new AuthenticationProperties();
		if (!string.IsNullOrEmpty(ticket))
		{
			// The ticket was issued by the authenticated link endpoint and binds this OAuth round-trip to
			// the user who requested it; it is single-use and short-lived.
			var consumed = await handoff.ConsumeAsync(ticket, ExternalAuthConstants.LinkTicketPurpose, descriptor.Key, ct);
			if (consumed is null)
			{
				return RedirectManageError(bff, "expired");
			}

			properties.Items[ExternalAuthConstants.PurposeItem] = ExternalAuthConstants.LinkFlow;
			properties.Items[ExternalAuthConstants.UserIdItem] = consumed.UserId.ToString(CultureInfo.InvariantCulture);
		}
		else
		{
			properties.Items[ExternalAuthConstants.PurposeItem] = ExternalAuthConstants.LoginFlow;
		}

		await http.ChallengeAsync(descriptor.Scheme, properties);
		return Results.Empty;
	}

	static async Task<IResult> CreateLinkChallengeAsync(
		string provider,
		HttpContext http,
		IExternalAuthProviderRegistry registry,
		IBffClientAuthenticator bff,
		IHandoffCodeService handoff,
		CancellationToken ct)
	{
		SetNoStore(http);
		var descriptor = registry.Find(provider);
		if (descriptor is null)
		{
			return Results.NotFound();
		}

		if (!bff.IsConfigured)
		{
			return Results.Problem("External sign-in is not configured.", statusCode: StatusCodes.Status503ServiceUnavailable);
		}

		var userId = GetCurrentUserId(http);
		if (!userId.HasValue)
		{
			return Results.Unauthorized();
		}

		var ticket = await handoff.IssueAsync(userId.Value, ExternalAuthConstants.LinkTicketPurpose, descriptor.Key, descriptor.CallbackPath, ct);
		var challengeUrl = $"{Routes.Prefix}{Routes.IdentityExternal}/{descriptor.Key}{Routes.Challenge}?ticket={Uri.EscapeDataString(ticket)}";
		return Results.Ok(new DtoExternalLinkChallenge(challengeUrl));
	}

	static async Task<IResult> ExchangeAsync(
		HttpContext http,
		DtoExternalExchangeRequest request,
		IBffClientAuthenticator bff,
		IHandoffCodeService handoff,
		UserManager<TblUser> userManager,
		SignInManager<TblUser> signInManager,
		IIdentityTokenIssuer tokenIssuer,
		LocoDbContext db,
		CancellationToken ct)
	{
		SetNoStore(http);

		var authorization = http.Request.Headers.Authorization.ToString();
		var bffAuthenticated = bff.TryAuthenticate(authorization, out var clientId) && !string.IsNullOrEmpty(clientId);
		var hasBasicHeader = authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase);
		var hasBearerHeader = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);

		if (hasBasicHeader && !bffAuthenticated)
		{
			return Results.Problem("Invalid client credentials.", statusCode: StatusCodes.Status401Unauthorized);
		}

		if (!bffAuthenticated && !string.IsNullOrWhiteSpace(authorization) && !hasBearerHeader)
		{
			return Results.Problem("Invalid client credentials.", statusCode: StatusCodes.Status401Unauthorized);
		}

		if (!bffAuthenticated && string.IsNullOrWhiteSpace(request?.CodeVerifier))
		{
			return Results.Problem("Invalid client credentials.", statusCode: StatusCodes.Status401Unauthorized);
		}

		if (request is null || string.IsNullOrWhiteSpace(request.Code))
		{
			return Results.Problem("Invalid or expired code.", statusCode: StatusCodes.Status400BadRequest);
		}

		ConsumedHandoffCode? consumed;
		if (bffAuthenticated)
		{
			consumed = await handoff.ConsumeAsync(request.Code, ExternalAuthConstants.LoginFlow, clientId!, ct);
		}
		else
		{
			if (!NativeAuthFlow.IsValidPkceVerifier(request.CodeVerifier))
			{
				return Results.Problem("Invalid or expired code.", statusCode: StatusCodes.Status400BadRequest);
			}

			consumed = await handoff.ConsumeAsync(
				request.Code,
				ExternalAuthConstants.NativeLoginPurpose,
				ExternalAuthConstants.NativeClientId,
				ct);
			if (consumed is null
				|| string.IsNullOrEmpty(consumed.CodeChallenge)
				|| !string.Equals(consumed.CodeChallengeMethod, NativeAuthFlow.PkceMethodS256, StringComparison.Ordinal))
			{
				return Results.Problem("Invalid or expired code.", statusCode: StatusCodes.Status400BadRequest);
			}

			var computedChallenge = NativeAuthFlow.ComputeCodeChallenge(request.CodeVerifier!);
			if (!NativeAuthFlow.FixedTimeEquals(computedChallenge, consumed.CodeChallenge))
			{
				return Results.Problem("Invalid or expired code.", statusCode: StatusCodes.Status400BadRequest);
			}
		}

		if (consumed is null)
		{
			return Results.Problem("Invalid or expired code.", statusCode: StatusCodes.Status400BadRequest);
		}

		var user = await userManager.FindByIdAsync(consumed.UserId.ToString(CultureInfo.InvariantCulture));
		if (user is null)
		{
			return Results.Problem("Invalid or expired code.", statusCode: StatusCodes.Status400BadRequest);
		}

		var principal = await signInManager.CreateUserPrincipalAsync(user);
		var tokens = await tokenIssuer.CreateTokenResponseAsync(principal, ct);
		var currentUser = await CurrentUserMapper.ToCurrentUserAsync(user, userManager, db, ct);
		return Results.Ok(new DtoExternalExchangeResponse(tokens, currentUser));
	}

	static async Task<IResult> GetAccountProvidersAsync(HttpContext http, IExternalLoginService loginService, CancellationToken ct)
	{
		SetNoStore(http);
		var userId = GetCurrentUserId(http);
		if (!userId.HasValue)
		{
			return Results.Unauthorized();
		}

		return Results.Ok(await loginService.GetProvidersAsync(userId.Value, ct));
	}

	static async Task<IResult> UnlinkAsync(
		string provider,
		HttpContext http,
		IExternalAuthProviderRegistry registry,
		IExternalLoginService loginService,
		CancellationToken ct)
	{
		SetNoStore(http);
		var descriptor = registry.Find(provider);
		if (descriptor is null)
		{
			return Results.NotFound();
		}

		var userId = GetCurrentUserId(http);
		if (!userId.HasValue)
		{
			return Results.Unauthorized();
		}

		var result = await loginService.UnlinkAsync(userId.Value, descriptor.Key, ct);
		return result.Outcome switch
		{
			ExternalLoginOutcome.Success => Results.NoContent(),
			ExternalLoginOutcome.NotFound => Results.NotFound(),
			ExternalLoginOutcome.LastSignInMethod => Results.Problem("Cannot unlink the last sign-in method.", statusCode: StatusCodes.Status409Conflict),
			_ => Results.Problem("Unable to unlink the sign-in method.", statusCode: StatusCodes.Status400BadRequest),
		};
	}

	static IResult RedirectManageError(IBffClientAuthenticator bff, string error) =>
		Results.Redirect(QueryHelpers.AddQueryString(bff.ManageUri, ExternalAuthConstants.LinkErrorQueryKey, error));

	static UniqueObjectId? GetCurrentUserId(HttpContext context) =>
		ulong.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

	static void SetNoStore(HttpContext http)
	{
		http.Response.Headers.CacheControl = "no-store";
		http.Response.Headers.Pragma = "no-cache";
	}
}