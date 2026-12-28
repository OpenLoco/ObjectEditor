using Definitions.Web;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace ObjectService.Identity.ExternalAuth;

public sealed record TestOAuthIdentity(string ProviderKey, string UserName, string? GlobalName);

public interface ITestOAuthProviderStore
{
	IReadOnlyList<TestOAuthIdentity> Identities { get; }

	TestOAuthIdentity? FindIdentity(string providerKey);

	string IssueCode(TestOAuthIdentity identity, string redirectUri, string? codeChallenge, string? codeChallengeMethod, DateTimeOffset expiresAtUtc);

	bool TryRedeemCode(string code, string redirectUri, string? codeVerifier, DateTimeOffset now, out TestOAuthIdentity identity);

	string IssueAccessToken(TestOAuthIdentity identity, DateTimeOffset now, TimeSpan lifetime);

	bool TryGetIdentity(string accessToken, DateTimeOffset now, out TestOAuthIdentity identity);
}

/// <summary>
/// In-memory state for the Development/Testing stub OAuth provider (authorization codes and access
/// tokens are single-use/expiring and never persisted). Registered only when the test provider is active.
/// </summary>
public sealed class TestOAuthProviderStore : ITestOAuthProviderStore
{
	private static readonly TestOAuthIdentity[] DefaultIdentities =
	[
		new("test-user-1", "test_user_one", "Test User One"),
		new("test-user-2", "test_user_two", "Test User Two"),
	];

	private readonly ConcurrentDictionary<string, PendingCode> _codes = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, PendingToken> _tokens = new(StringComparer.Ordinal);
	private readonly IReadOnlyList<TestOAuthIdentity> _identities;

	private sealed record PendingCode(TestOAuthIdentity Identity, string RedirectUri, string? CodeChallenge, string? CodeChallengeMethod, DateTimeOffset ExpiresAtUtc);

	private sealed record PendingToken(TestOAuthIdentity Identity, DateTimeOffset ExpiresAtUtc);

	public TestOAuthProviderStore(IOptions<TestProviderOptions> options)
	{
		var configured = options.Value.Identities
			.Where(i => !string.IsNullOrWhiteSpace(i.ProviderKey))
			.Select(i =>
			{
				var key = i.ProviderKey.Trim();
				var display = string.IsNullOrWhiteSpace(i.DisplayName) ? null : i.DisplayName.Trim();
				var userName = string.IsNullOrWhiteSpace(display) ? key : new string([.. display.Where(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.')]);
				return new TestOAuthIdentity(key, string.IsNullOrWhiteSpace(userName) ? key : userName, display);
			})
			.ToArray();

		_identities = configured.Length > 0 ? configured : DefaultIdentities;
	}

	public IReadOnlyList<TestOAuthIdentity> Identities => _identities;

	public TestOAuthIdentity? FindIdentity(string providerKey) =>
		_identities.FirstOrDefault(i => string.Equals(i.ProviderKey, providerKey, StringComparison.Ordinal));

	public string IssueCode(TestOAuthIdentity identity, string redirectUri, string? codeChallenge, string? codeChallengeMethod, DateTimeOffset expiresAtUtc)
	{
		Cleanup();
		var code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
		_codes[code] = new PendingCode(identity, redirectUri, codeChallenge, codeChallengeMethod, expiresAtUtc);
		return code;
	}

	public bool TryRedeemCode(string code, string redirectUri, string? codeVerifier, DateTimeOffset now, out TestOAuthIdentity identity)
	{
		identity = null!;
		if (string.IsNullOrWhiteSpace(code) || !_codes.TryRemove(code, out var pending))
		{
			return false;
		}

		if (pending.ExpiresAtUtc <= now || !string.Equals(pending.RedirectUri, redirectUri, StringComparison.Ordinal))
		{
			return false;
		}

		if (!string.IsNullOrEmpty(pending.CodeChallenge))
		{
			if (string.IsNullOrEmpty(codeVerifier)
				|| !string.Equals(pending.CodeChallengeMethod, OAuthConstants.CodeChallengeMethodS256, StringComparison.Ordinal))
			{
				return false;
			}

			var computed = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(codeVerifier)));
			if (!FixedTimeEquals(computed, pending.CodeChallenge))
			{
				return false;
			}
		}

		identity = pending.Identity;
		return true;
	}

	public string IssueAccessToken(TestOAuthIdentity identity, DateTimeOffset now, TimeSpan lifetime)
	{
		Cleanup();
		var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
		_tokens[token] = new PendingToken(identity, now + lifetime);
		return token;
	}

	public bool TryGetIdentity(string accessToken, DateTimeOffset now, out TestOAuthIdentity identity)
	{
		identity = null!;
		if (string.IsNullOrWhiteSpace(accessToken) || !_tokens.TryGetValue(accessToken, out var pending) || pending.ExpiresAtUtc <= now)
		{
			return false;
		}

		identity = pending.Identity;
		return true;
	}

	private void Cleanup(DateTimeOffset? now = null)
	{
		var cutoff = now ?? DateTimeOffset.UtcNow;
		foreach (var entry in _codes)
		{
			if (entry.Value.ExpiresAtUtc <= cutoff)
			{
				_ = _codes.TryRemove(entry.Key, out _);
			}
		}

		foreach (var entry in _tokens)
		{
			if (entry.Value.ExpiresAtUtc <= cutoff)
			{
				_ = _tokens.TryRemove(entry.Key, out _);
			}
		}
	}

	private static bool FixedTimeEquals(string left, string right) =>
		CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}

/// <summary>
/// OAuth handler for the Development/Testing stub provider. It uses the framework OAuth handler for
/// state/correlation/PKCE handling but derives the stub's authorize/token/userinfo URLs from the
/// incoming request, so it works under any host/port (including Aspire) without extra configuration.
/// </summary>
public sealed class TestOAuthHandler(IOptionsMonitor<OAuthOptions> options, ILoggerFactory logger, UrlEncoder encoder)
	: OAuthHandler<OAuthOptions>(options, logger, encoder)
{
	public const string AuthorizePath = "/v2/identity/external/test/authorize";
	public const string DecisionPath = "/v2/identity/external/test/authorize/decision";
	public const string TokenPath = "/v2/identity/external/test/token";
	public const string UserInfoPath = "/v2/identity/external/test/userinfo";

	protected override string BuildChallengeUrl(AuthenticationProperties properties, string redirectUri)
	{
		var parameters = new Dictionary<string, string?>
		{
			["client_id"] = Options.ClientId,
			["scope"] = FormatScope(),
			["response_type"] = "code",
			["redirect_uri"] = redirectUri,
		};

		if (Options.UsePkce)
		{
			var codeVerifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
			properties.Items[OAuthConstants.CodeVerifierKey] = codeVerifier;
			var codeChallenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(codeVerifier)));
			parameters[OAuthConstants.CodeChallengeKey] = codeChallenge;
			parameters[OAuthConstants.CodeChallengeMethodKey] = OAuthConstants.CodeChallengeMethodS256;
		}

		parameters["state"] = Options.StateDataFormat.Protect(properties);
		return QueryHelpers.AddQueryString(BuildRedirectUri(new PathString(AuthorizePath)), parameters);
	}

	protected override async Task<OAuthTokenResponse> ExchangeCodeAsync(OAuthCodeExchangeContext context)
	{
		var parameters = new Dictionary<string, string>
		{
			["client_id"] = Options.ClientId,
			["client_secret"] = Options.ClientSecret,
			["redirect_uri"] = context.RedirectUri,
			["code"] = context.Code,
			["grant_type"] = "authorization_code",
		};

		if (context.Properties.Items.TryGetValue(OAuthConstants.CodeVerifierKey, out var codeVerifier))
		{
			parameters["code_verifier"] = codeVerifier!;
			context.Properties.Items.Remove(OAuthConstants.CodeVerifierKey);
		}

		using var request = new HttpRequestMessage(HttpMethod.Post, BuildRedirectUri(new PathString(TokenPath)))
		{
			Content = new FormUrlEncodedContent(parameters),
		};
		request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

		using var response = await Backchannel.SendAsync(request, Context.RequestAborted);
		var body = await response.Content.ReadAsStringAsync(Context.RequestAborted);
		if (!response.IsSuccessStatusCode)
		{
			return OAuthTokenResponse.Failed(new AuthenticationFailureException("The test OAuth provider rejected the authorization code."));
		}

		return OAuthTokenResponse.Success(JsonDocument.Parse(body));
	}

	protected override async Task<AuthenticationTicket> CreateTicketAsync(ClaimsIdentity identity, AuthenticationProperties properties, OAuthTokenResponse tokens)
	{
		using var request = new HttpRequestMessage(HttpMethod.Get, BuildRedirectUri(new PathString(UserInfoPath)));
		request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
		using var response = await Backchannel.SendAsync(request, Context.RequestAborted);
		if (!response.IsSuccessStatusCode)
		{
			return null!;
		}

		var payload = await response.Content.ReadAsStringAsync(Context.RequestAborted);
		using var user = JsonDocument.Parse(payload);
		var context = new OAuthCreatingTicketContext(new ClaimsPrincipal(identity), properties, Context, Scheme, Options, Backchannel, tokens, user.RootElement);
		await Events.CreatingTicket(context);
		return new AuthenticationTicket(context.Principal!, context.Properties, Scheme.Name);
	}
}

/// <summary>
/// HTTP surface of the Development/Testing stub OAuth provider: an approve/deny authorization page,
/// a token endpoint and a userinfo endpoint. Mapped only when the test provider is active and
/// excluded from the OpenAPI description so it never appears as a production provider.
/// </summary>
public static class TestOAuthProviderEndpoints
{
	private const string TestCallbackPath = "/v2/identity/external/test/callback";

	public static void MapRoutes(IEndpointRouteBuilder identityGroup)
	{
		var group = identityGroup.MapGroup($"{Routes.External}/{ExternalAuthConstants.LoginProviderTest}");
		_ = group.MapGet("/authorize", AuthorizePageAsync).AllowAnonymous().ExcludeFromDescription();
		_ = group.MapPost("/authorize/decision", DecisionAsync).AllowAnonymous().ExcludeFromDescription();
		_ = group.MapPost("/token", TokenAsync).AllowAnonymous().ExcludeFromDescription();
		_ = group.MapGet("/userinfo", UserInfoAsync).AllowAnonymous().ExcludeFromDescription();
	}

	private static async Task<IResult> AuthorizePageAsync(
		HttpContext http,
		[FromQuery(Name = "client_id")] string? clientId,
		[FromQuery(Name = "redirect_uri")] string? redirectUri,
		[FromQuery(Name = "response_type")] string? responseType,
		[FromQuery] string? state,
		[FromQuery(Name = "code_challenge")] string? codeChallenge,
		[FromQuery(Name = "code_challenge_method")] string? codeChallengeMethod,
		[FromServices] ITestOAuthProviderStore store,
		[FromServices] IAntiforgery antiforgery)
	{
		var error = ValidateAuthorizationRequest(http, clientId, redirectUri, responseType, state, codeChallenge, codeChallengeMethod);
		if (error is not null)
		{
			return Results.BadRequest(error);
		}

		var tokens = antiforgery.GetAndStoreTokens(http);
		var html = new StringBuilder();
		_ = html.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Test OAuth Provider</title></head><body>");
		_ = html.Append("<h1>Test OAuth Provider</h1><p>Choose a fake identity to approve sign-in.</p>");
		_ = html.Append("<form method=\"post\" action=\"").Append(WebUtility.HtmlEncode(http.Request.PathBase + TestOAuthHandler.DecisionPath)).Append("\">");
		_ = html.Append("<input type=\"hidden\" name=\"").Append(WebUtility.HtmlEncode(tokens.FormFieldName)).Append("\" value=\"").Append(WebUtility.HtmlEncode(tokens.RequestToken)).Append("\">");
		AppendHidden(html, "redirect_uri", redirectUri!);
		AppendHidden(html, "state", state!);
		AppendHidden(html, "code_challenge", codeChallenge!);
		AppendHidden(html, "code_challenge_method", codeChallengeMethod!);
		foreach (var identity in store.Identities)
		{
			_ = html.Append("<p><button type=\"submit\" name=\"approve\" value=\"").Append(WebUtility.HtmlEncode(identity.ProviderKey)).Append("\">Continue as ")
				.Append(WebUtility.HtmlEncode(identity.GlobalName ?? identity.UserName)).Append(" (")
				.Append(WebUtility.HtmlEncode(identity.ProviderKey)).Append(")</button></p>");
		}

		_ = html.Append("<p><button type=\"submit\" name=\"deny\" value=\"1\">Deny</button></p></form></body></html>");

		http.Response.Headers.CacheControl = "no-store";
		http.Response.Headers.Pragma = "no-cache";
		http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; form-action 'self'; base-uri 'none'; frame-ancestors 'none'";
		return await Task.FromResult(Results.Content(html.ToString(), "text/html; charset=utf-8", Encoding.UTF8));
	}

	private static async Task<IResult> DecisionAsync(HttpContext http, [FromServices] ITestOAuthProviderStore store, [FromServices] IAntiforgery antiforgery, [FromServices] TimeProvider timeProvider)
	{
		if (!http.Request.HasFormContentType)
		{
			return Results.BadRequest("Invalid request.");
		}

		try
		{
			await antiforgery.ValidateRequestAsync(http);
		}
		catch (AntiforgeryValidationException)
		{
			return Results.BadRequest("Invalid request.");
		}

		var form = await http.Request.ReadFormAsync(http.RequestAborted);
		var redirectUri = form["redirect_uri"].ToString();
		var state = form["state"].ToString();
		var codeChallenge = form["code_challenge"].ToString();
		var codeChallengeMethod = form["code_challenge_method"].ToString();

		var error = ValidateAuthorizationRequest(http, ExternalAuthConstants.TestProviderClientId, redirectUri, "code", state, codeChallenge, codeChallengeMethod);
		if (error is not null)
		{
			return Results.BadRequest(error);
		}

		if (!string.IsNullOrEmpty(form["deny"]))
		{
			return Results.Redirect(QueryHelpers.AddQueryString(redirectUri, new Dictionary<string, string?> { ["error"] = "access_denied", ["state"] = state }));
		}

		var providerKey = form["approve"].ToString();
		var identity = string.IsNullOrEmpty(providerKey) ? null : store.FindIdentity(providerKey);
		if (identity is null)
		{
			return Results.BadRequest("Unknown test identity.");
		}

		var code = store.IssueCode(identity, redirectUri, codeChallenge, codeChallengeMethod, timeProvider.GetUtcNow().AddMinutes(1));
		return Results.Redirect(QueryHelpers.AddQueryString(redirectUri, new Dictionary<string, string?> { ["code"] = code, ["state"] = state }));
	}

	private static async Task<IResult> TokenAsync(HttpContext http, [FromServices] ITestOAuthProviderStore store, [FromServices] TimeProvider timeProvider)
	{
		if (!http.Request.HasFormContentType)
		{
			return Results.BadRequest(new { error = "invalid_request" });
		}

		var form = await http.Request.ReadFormAsync(http.RequestAborted);
		var clientId = form["client_id"].ToString();
		var clientSecret = form["client_secret"].ToString();
		var grantType = form["grant_type"].ToString();
		var code = form["code"].ToString();
		var redirectUri = form["redirect_uri"].ToString();
		var codeVerifier = form["code_verifier"].ToString();

		if (!FixedTimeEquals(clientId, ExternalAuthConstants.TestProviderClientId)
			|| !FixedTimeEquals(clientSecret, ExternalAuthConstants.TestProviderClientSecret)
			|| !string.Equals(grantType, "authorization_code", StringComparison.Ordinal)
			|| !store.TryRedeemCode(code, redirectUri, codeVerifier, timeProvider.GetUtcNow(), out var identity))
		{
			return Results.Json(new { error = "invalid_grant" }, statusCode: StatusCodes.Status400BadRequest);
		}

		const int expiresInSeconds = 300;
		var accessToken = store.IssueAccessToken(identity, timeProvider.GetUtcNow(), TimeSpan.FromSeconds(expiresInSeconds));
		http.Response.Headers.CacheControl = "no-store";
		return Results.Json(new
		{
			access_token = accessToken,
			token_type = "Bearer",
			expires_in = expiresInSeconds,
			scope = "identify",
		});
	}

	private static IResult UserInfoAsync(HttpContext http, [FromServices] ITestOAuthProviderStore store, [FromServices] TimeProvider timeProvider)
	{
		var header = http.Request.Headers.Authorization.ToString();
		const string prefix = "Bearer ";
		if (!header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
			|| !store.TryGetIdentity(header[prefix.Length..].Trim(), timeProvider.GetUtcNow(), out var identity))
		{
			return Results.Unauthorized();
		}

		http.Response.Headers.CacheControl = "no-store";
		return Results.Json(new
		{
			id = identity.ProviderKey,
			username = identity.UserName,
			global_name = identity.GlobalName,
		});
	}

	private static string? ValidateAuthorizationRequest(
		HttpContext http,
		string? clientId,
		string? redirectUri,
		string? responseType,
		string? state,
		string? codeChallenge,
		string? codeChallengeMethod)
	{
		if (!string.Equals(clientId, ExternalAuthConstants.TestProviderClientId, StringComparison.Ordinal))
		{
			return "Invalid client.";
		}

		if (!string.Equals(responseType, "code", StringComparison.Ordinal))
		{
			return "Invalid response_type.";
		}

		if (string.IsNullOrWhiteSpace(state) || state.Length > 4096)
		{
			return "Invalid state.";
		}

		if (string.IsNullOrWhiteSpace(codeChallenge) || !string.Equals(codeChallengeMethod, "S256", StringComparison.Ordinal))
		{
			return "PKCE is required.";
		}

		var expectedRedirect = $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}{TestCallbackPath}";
		if (string.IsNullOrWhiteSpace(redirectUri) || !string.Equals(redirectUri, expectedRedirect, StringComparison.Ordinal))
		{
			return "Invalid redirect_uri.";
		}

		return null;
	}

	private static void AppendHidden(StringBuilder html, string name, string value)
	{
		_ = html.Append("<input type=\"hidden\" name=\"").Append(WebUtility.HtmlEncode(name)).Append("\" value=\"").Append(WebUtility.HtmlEncode(value)).Append("\">");
	}

	private static bool FixedTimeEquals(string left, string right) =>
		CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));
}