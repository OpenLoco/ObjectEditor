using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Definitions.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ObjectService.Web.Bff;

/// <summary>
/// Authenticates browser requests from the opaque BFF session cookie. The cookie only contains a
/// session id; API tokens and user details stay in <see cref="BffSessionStore"/> on the server.
/// </summary>
public sealed class BffSessionAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
	private readonly BffSessionStore sessionStore;

	public BffSessionAuthenticationHandler(
		IOptionsMonitor<AuthenticationSchemeOptions> options,
		ILoggerFactory logger,
		UrlEncoder encoder,
		BffSessionStore sessionStore)
		: base(options, logger, encoder)
	{
		this.sessionStore = sessionStore;
	}

	protected override Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		if (!Request.Cookies.TryGetValue(BffAuthenticationDefaults.SessionCookieName, out var sessionId)
			|| string.IsNullOrEmpty(sessionId))
		{
			return Task.FromResult(AuthenticateResult.NoResult());
		}

		if (!sessionStore.TryGet(sessionId, out var session))
		{
			return Task.FromResult(AuthenticateResult.Fail("The session has expired."));
		}

		var identity = new ClaimsIdentity(BuildClaims(session), Scheme.Name);
		var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
		return Task.FromResult(AuthenticateResult.Success(ticket));
	}

	protected override Task HandleChallengeAsync(AuthenticationProperties properties)
	{
		if (IsBffOrNonGetRequest())
		{
			Response.StatusCode = StatusCodes.Status401Unauthorized;
			return Task.CompletedTask;
		}

		var returnUrl = Request.PathBase + Request.Path + Request.QueryString;
		Response.Redirect($"/account/login?returnUrl={Uri.EscapeDataString(returnUrl)}");
		return Task.CompletedTask;
	}

	protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
	{
		if (IsBffOrNonGetRequest())
		{
			Response.StatusCode = StatusCodes.Status403Forbidden;
			return Task.CompletedTask;
		}

		Response.Redirect("/account/access-denied");
		return Task.CompletedTask;
	}

	private bool IsBffOrNonGetRequest()
		=> Request.Path.StartsWithSegments("/bff", StringComparison.OrdinalIgnoreCase)
			|| !HttpMethods.IsGet(Request.Method);

	internal static List<Claim> BuildClaims(BffSession session)
	{
		var user = session.User;
		var claims = new List<Claim>
		{
			new(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
			new(ClaimTypes.Name, user.UserName),
			new(ClaimTypes.Email, user.Email),
			new(BffClaimTypes.SessionId, session.Id),
		};

		if (user.EmailIsConfirmed)
		{
			claims.Add(new Claim(BffClaimTypes.EmailConfirmed, "true"));
		}

		foreach (var role in user.Roles)
		{
			claims.Add(new Claim(ClaimTypes.Role, role));
		}

		foreach (var permission in user.Permissions)
		{
			claims.Add(new Claim(LocoPermissions.ClaimType, permission));
		}

		return claims;
	}
}