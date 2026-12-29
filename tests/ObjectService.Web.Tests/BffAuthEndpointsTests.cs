using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class BffAuthEndpointsTests
{
	private const string BffClientId = "objectservice-web-test";
	private const string BffClientSecret = "test-bff-client-secret";
	private const string ApiBase = "https://api.test";

	private static BffEndpointsFactory CreateFactory() => new();

	private static HttpClient CreateClient(BffEndpointsFactory factory) => factory.CreateClient(new WebApplicationFactoryClientOptions
	{
		AllowAutoRedirect = false,
		BaseAddress = new Uri("https://localhost"),
	});

	private static (string Cookie, string Token) CreateAntiforgery(BffEndpointsFactory factory, BffSession? session = null)
	{
		using var scope = factory.Services.CreateScope();
		var antiforgery = scope.ServiceProvider.GetRequiredService<IAntiforgery>();
		var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
		if (session is not null)
		{
			// Antiforgery tokens are bound to the authenticated claims, so use the same claims the
			// BffSessionAuthenticationHandler produces for the session.
			context.User = new ClaimsPrincipal(new ClaimsIdentity(BffSessionAuthenticationHandler.BuildClaims(session), "Test"));
		}

		var tokens = antiforgery.GetAndStoreTokens(context);
		Assert.That(tokens.RequestToken, Is.Not.Null.And.Not.Empty);
		var cookie = context.Response.Headers.SetCookie.ToString().Split(';', 2)[0];
		Assert.That(cookie, Is.Not.Empty);
		return (cookie, tokens.RequestToken!);
	}

	private static HttpRequestMessage PostForm(string url, string? cookie, string? token, IDictionary<string, string>? fields = null)
	{
		var values = new List<KeyValuePair<string, string>>();
		if (token is not null)
		{
			values.Add(new("__RequestVerificationToken", token));
		}

		if (fields is not null)
		{
			values.AddRange(fields);
		}

		var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(values) };
		if (!string.IsNullOrEmpty(cookie))
		{
			request.Headers.Add("Cookie", cookie);
		}

		return request;
	}

	private static string? FindCookie(HttpResponseMessage response, string name)
	{
		if (!response.Headers.TryGetValues("Set-Cookie", out var values))
		{
			return null;
		}

		foreach (var header in values)
		{
			var pair = header.Split(';', 2)[0];
			var separator = pair.IndexOf('=');
			if (separator > 0 && string.Equals(pair[..separator], name, StringComparison.Ordinal))
			{
				return pair[(separator + 1)..];
			}
		}

		return null;
	}

	private static string? FindDecodedCookie(HttpResponseMessage response, string name)
		=> FindCookie(response, name) is { } raw ? Uri.UnescapeDataString(raw) : null;

	private static string[] FindSetCookies(HttpResponseMessage response, string name)
		=> response.Headers.TryGetValues("Set-Cookie", out var values)
			? values.Where(v => v.StartsWith(name + "=", StringComparison.Ordinal)).ToArray()
			: [];

	private static BffSession AddSessionFor(BffEndpointsFactory factory)
		=> TestFactory.AddSession(factory.Services.GetRequiredService<BffSessionStore>());

	[Test]
	public async Task StartLogin_WithoutAntiforgery_ReturnsBadRequest()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.SendAsync(PostForm("/bff/auth/discord/start", cookie: null, token: null));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(factory.ApiRequests, Is.Empty);
		Assert.That(FindCookie(response, BffOAuthState.CookieName), Is.Null);
	}

	[Test]
	public async Task StartLogin_InvalidProvider_ReturnsBadRequest()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var (cookie, token) = CreateAntiforgery(factory);

		using var response = await client.SendAsync(PostForm("/bff/auth/bad.provider/start", cookie, token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task StartLogin_RedirectsToApiChallengeAndSetsHardenedStateCookie()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var (cookie, token) = CreateAntiforgery(factory);

		using var response = await client.SendAsync(PostForm(
			"/bff/auth/discord/start",
			cookie,
			token,
			new Dictionary<string, string> { ["returnUrl"] = "/objects?page=2" }));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo($"{ApiBase}/v2/identity/external/discord/challenge"));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		Assert.That(factory.ApiRequests, Is.Empty);

		var encodedState = FindCookie(response, BffOAuthState.CookieName);
		Assert.That(encodedState, Is.Not.Null);
		var decoded = BffOAuthState.TryDecode(encodedState, DateTimeOffset.UtcNow);
		Assert.That(decoded, Is.Not.Null);
		Assert.That(decoded!.Provider, Is.EqualTo("discord"));
		Assert.That(decoded.ReturnUrl, Is.EqualTo("/objects?page=2"));

		var setCookie = FindSetCookies(response, BffOAuthState.CookieName).Single();
		Assert.That(setCookie, Does.Contain("httponly").IgnoreCase);
		Assert.That(setCookie, Does.Contain("samesite=lax").IgnoreCase);
		Assert.That(setCookie, Does.Contain("secure").IgnoreCase);
		Assert.That(setCookie, Does.Contain("path=/").IgnoreCase);
	}

	[Test]
	public async Task StartLogin_NonLocalReturnUrl_FallsBackToManagePage()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var (cookie, token) = CreateAntiforgery(factory);

		using var response = await client.SendAsync(PostForm(
			"/bff/auth/test/start",
			cookie,
				token,
			new Dictionary<string, string> { ["returnUrl"] = "//evil.example/phish" }));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var decoded = BffOAuthState.TryDecode(FindCookie(response, BffOAuthState.CookieName), DateTimeOffset.UtcNow);
		Assert.That(decoded!.ReturnUrl, Is.EqualTo("/account/manage"));
	}

	[TestCase("")]
	[TestCase("http://api.test")]
	public async Task StartLogin_InProductionWithMissingOrInsecureApiBase_RedirectsToLoginError(string apiBase)
	{
		using var factory = new BffEndpointsFactory
		{
			EnvironmentName = Environments.Production,
			ApiPublicBaseUrl = apiBase,
		};
		using var client = CreateClient(factory);
		var (cookie, token) = CreateAntiforgery(factory);

		using var response = await client.SendAsync(PostForm("/bff/auth/discord/start", cookie, token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?error=oauth_failed"));
		Assert.That(FindCookie(response, BffOAuthState.CookieName), Is.Null);
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task Callback_MissingStateCookie_RedirectsToLoginErrorAndClearsCookie()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.GetAsync("/bff/auth/callback?code=handoff");

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?error=oauth_failed"));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		Assert.That(FindSetCookies(response, BffOAuthState.CookieName).Single(), Does.Contain("expires=").IgnoreCase);
		Assert.That(factory.ApiRequests, Is.Empty);
		Assert.That(FindCookie(response, BffAuthenticationDefaults.SessionCookieName), Is.Null);
	}

	[Test]
	public async Task Callback_ExpiredOrTamperedState_RedirectsToLoginError()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var expired = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow - BffOAuthState.Lifetime - TimeSpan.FromMinutes(1)).Encode();
		var tampered = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow).Encode().Replace(".discord.", "..bad.");

		foreach (var state in new[] { expired, tampered })
		{
			var request = new HttpRequestMessage(HttpMethod.Get, "/bff/auth/callback?code=handoff");
			request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={state}");
			using var response = await client.SendAsync(request);
			Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?error=oauth_failed"));
		}

		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[TestCase("access_denied", "access_denied")]
	[TestCase("server_error", "oauth_failed")]
	public async Task Callback_ProviderError_RedirectsToLoginError(string error, string expectedCode)
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var state = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow).Encode();

		var request = new HttpRequestMessage(HttpMethod.Get, $"/bff/auth/callback?error={error}");
		request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={state}");
		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo($"/account/login?error={expectedCode}"));
		Assert.That(factory.ApiRequests, Is.Empty);
		Assert.That(FindCookie(response, BffAuthenticationDefaults.SessionCookieName), Is.Null);
	}

	[Test]
	public async Task Callback_MissingCode_RedirectsToLoginError()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var state = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow).Encode();
		var request = new HttpRequestMessage(HttpMethod.Get, "/bff/auth/callback");
		request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={state}");

		using var response = await client.SendAsync(request);

		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?error=oauth_failed"));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task Callback_ExchangeFailure_RedirectsToLoginErrorAndCreatesNoSession()
	{
		using var factory = CreateFactory();
		factory.Responder = request =>
		{
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/external/exchange"));
			return RecordingHandler.Problem("{\"title\":\"Bad Request\",\"detail\":\"Invalid handoff code\"}", HttpStatusCode.BadRequest);
		};
		using var client = CreateClient(factory);
		var state = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow).Encode();
		var request = new HttpRequestMessage(HttpMethod.Get, "/bff/auth/callback?code=bad-code");
		request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={state}");

		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?error=oauth_failed"));
		Assert.That(FindCookie(response, BffAuthenticationDefaults.SessionCookieName), Is.Null);
		Assert.That(factory.Services.GetRequiredService<BffSessionStore>().Count, Is.Zero);
	}

	[Test]
	public async Task Callback_Success_ExchangesHandoffWithClientCredentialsAndSetsOpaqueSessionCookie()
	{
		using var factory = CreateFactory();
		const string apiAccessToken = "api-access-token-do-not-leak";
		const string apiRefreshToken = "api-refresh-token-do-not-leak";
		factory.Responder = request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/external/exchange"));
			Assert.That(request.Headers.Authorization?.Scheme, Is.EqualTo("Basic"));
			var credentials = Encoding.UTF8.GetString(Convert.FromBase64String(request.Headers.Authorization!.Parameter!));
			Assert.That(credentials, Is.EqualTo($"{BffClientId}:{BffClientSecret}"));
			return RecordingHandler.Json(new DtoExternalExchangeResponse(
				new DtoIdentityTokenResponse("Bearer", apiAccessToken, 3600, apiRefreshToken),
				TestFactory.User(id: 9, userName: "discorduser")));
		};
		using var client = CreateClient(factory);
		var state = BffOAuthState.Create("discord", "/objects?page=2", DateTimeOffset.UtcNow).Encode();
		var request = new HttpRequestMessage(HttpMethod.Get, "/bff/auth/callback?code=one-time-handoff");
		request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={state}");

		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/objects?page=2"));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		using (var body = JsonDocument.Parse(factory.Handler.Bodies[0]!))
		{
			Assert.That(body.RootElement.GetProperty("code").GetString(), Is.EqualTo("one-time-handoff"));
		}

		var sessionStore = factory.Services.GetRequiredService<BffSessionStore>();
		Assert.That(sessionStore.Count, Is.EqualTo(1));
		var sessionCookie = FindCookie(response, BffAuthenticationDefaults.SessionCookieName);
		Assert.That(sessionCookie, Is.Not.Null.And.Not.Empty);
		Assert.That(sessionCookie, Is.Not.EqualTo(apiAccessToken));
		Assert.That(sessionCookie, Is.Not.EqualTo(apiRefreshToken));
		Assert.That(sessionCookie, Does.Not.Contain(apiAccessToken));
		Assert.That(sessionStore.TryGet(sessionCookie!, out var session), Is.True);
		Assert.That(session!.AccessToken, Is.EqualTo(apiAccessToken));
		Assert.That(session.RefreshToken, Is.EqualTo(apiRefreshToken));
		Assert.That(session.User.Id, Is.EqualTo(9UL));

		var setCookie = FindSetCookies(response, BffAuthenticationDefaults.SessionCookieName).Single();
		Assert.That(setCookie, Does.Contain("httponly").IgnoreCase);
		Assert.That(setCookie, Does.Contain("samesite=lax").IgnoreCase);
		Assert.That(setCookie, Does.Contain("secure").IgnoreCase);
		Assert.That(setCookie, Does.Not.Contain("api-access-token"));
		Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);
	}

	[Test]
	public async Task DevLogin_ApiFailure_RedirectsToUnifiedAuthWithError()
	{
		using var factory = CreateFactory();
		factory.Responder = request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/dev-login"));
			return RecordingHandler.Problem("{\"title\":\"Unauthorized\",\"detail\":\"Dev login is disabled\"}", HttpStatusCode.Unauthorized);
		};
		using var client = CreateClient(factory);
		var (cookie, token) = CreateAntiforgery(factory);

		using var response = await client.SendAsync(PostForm("/bff/dev-login", cookie, token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?mode=login&error=dev_login_failed&devError=Dev%20login%20is%20disabled"));
		Assert.That(factory.Services.GetRequiredService<BffSessionStore>().Count, Is.Zero);
	}

	[Test]
	public async Task LinkStart_WithoutSession_ReturnsUnauthorized()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.SendAsync(PostForm("/bff/auth/discord/link/start", cookie: null, token: null));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task LinkStart_WithoutAntiforgery_ReturnsBadRequest()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);

		using var response = await client.SendAsync(PostForm(
			"/bff/auth/discord/link/start",
			$"{BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token: null));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task LinkStart_WithSessionAndAntiforgery_RedirectsToApiLinkChallenge()
	{
		using var factory = CreateFactory();
		const string challengePath = "/v2/identity/external/discord/link-callback?state=challenge-123";
		factory.Responder = request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/external/discord/link"));
			Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
			return RecordingHandler.Json(new DtoExternalLinkChallenge(challengePath));
		};
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/auth/discord/link/start",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo(ApiBase + challengePath));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
	}

	[TestCase("https://evil.example/steal")]
	[TestCase("//evil.example/steal")]
	[TestCase("javascript:alert(1)")]
	[TestCase("relative/path")]
	public async Task LinkStart_ApiReturnsNonRootRelativeChallenge_RedirectsToLinkError(string challengeUrl)
	{
		using var factory = CreateFactory();
		factory.Responder = _ => RecordingHandler.Json(new DtoExternalLinkChallenge(challengeUrl));
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/auth/discord/link/start",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage?linkError=failed"));
	}

	[Test]
	public async Task LinkStart_ApiFailure_RedirectsToLinkError()
	{
		using var factory = CreateFactory();
		factory.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/auth/discord/link/start",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage?linkError=failed"));
	}

	[Test]
	public async Task Unlink_WithoutSession_ReturnsUnauthorized()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/bff/account/providers/discord/unlink"));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}

	[Test]
	public async Task Unlink_WithoutAntiforgery_ReturnsBadRequest()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);

		var request = new HttpRequestMessage(HttpMethod.Post, "/bff/account/providers/discord/unlink");
		request.Headers.Add("Cookie", $"{BffAuthenticationDefaults.SessionCookieName}={session.Id}");
		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[TestCase("bad.provider")]
	[TestCase("has space")]
	public async Task Unlink_InvalidProvider_ReturnsBadRequest(string provider)
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			$"/bff/account/providers/{Uri.EscapeDataString(provider)}/unlink",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task Unlink_Success_SetsSuccessFlashAndRedirectsToManage()
	{
		using var factory = CreateFactory();
		factory.Responder = request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Delete));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/manage/providers/discord"));
			Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
			return new HttpResponseMessage(HttpStatusCode.NoContent);
		};
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/account/providers/discord/unlink",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage"));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		Assert.That(FindDecodedCookie(response, IdentityRedirectManager.StatusCookieName), Is.EqualTo("s:Sign-in method disconnected."));
		var flash = FindSetCookies(response, IdentityRedirectManager.StatusCookieName).Single();
		Assert.That(flash, Does.Contain("httponly").IgnoreCase);
		Assert.That(flash, Does.Contain("samesite=strict").IgnoreCase);
		Assert.That(flash, Does.Contain("secure").IgnoreCase);
	}

	[Test]
	public async Task Unlink_NotFound_SetsErrorFlash()
	{
		using var factory = CreateFactory();
		factory.Responder = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/account/providers/discord/unlink",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage"));
		Assert.That(FindDecodedCookie(response, IdentityRedirectManager.StatusCookieName), Is.EqualTo("e:That sign-in method is not available."));
	}

	[Test]
	public async Task Unlink_Conflict_SetsOnlySignInMethodErrorFlash()
	{
		using var factory = CreateFactory();
		factory.Responder = _ => RecordingHandler.Problem("{\"title\":\"Conflict\"}", HttpStatusCode.Conflict);
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/account/providers/discord/unlink",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage"));
		Assert.That(FindDecodedCookie(response, IdentityRedirectManager.StatusCookieName), Is.EqualTo("e:You cannot disconnect your only sign-in method."));
	}

	[Test]
	public async Task Unlink_ServerError_SetsGenericErrorFlash()
	{
		using var factory = CreateFactory();
		factory.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var (cookie, token) = CreateAntiforgery(factory, session);

		using var response = await client.SendAsync(PostForm(
			"/bff/account/providers/discord/unlink",
			$"{cookie}; {BffAuthenticationDefaults.SessionCookieName}={session.Id}",
			token));

		Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage"));
		Assert.That(FindDecodedCookie(response, IdentityRedirectManager.StatusCookieName), Is.EqualTo("e:Unable to disconnect that sign-in method."));
	}

	[Test]
	public async Task Export_WithoutSession_ReturnsUnauthorized()
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.GetAsync("/bff/account/export");

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		Assert.That(factory.ApiRequests, Is.Empty);
	}

	[Test]
	public async Task Export_Success_ReturnsJsonAttachmentWithHardenedHeaders()
	{
		using var factory = CreateFactory();
		const string json = "{\"profile\":{\"id\":1},\"likes\":[]}";
		factory.Responder = request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/manage/export"));
			Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
			var content = new StringContent(json, Encoding.UTF8, "application/json");
			content.Headers.ContentDisposition = new("attachment") { FileName = "openloco-account-export-20260102.json" };
			return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
		};
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var request = new HttpRequestMessage(HttpMethod.Get, "/bff/account/export");
		request.Headers.Add("Cookie", $"{BffAuthenticationDefaults.SessionCookieName}={session.Id}");

		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
		Assert.That(response.Content.Headers.ContentDisposition?.DispositionType, Is.EqualTo("attachment"));
		Assert.That(response.Content.Headers.ContentDisposition?.FileName?.Trim('"'), Is.EqualTo("openloco-account-export-20260102.json"));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
		Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo(json));
	}

	[Test]
	public async Task Export_MissingContentDisposition_UsesDefaultFileName()
	{
		using var factory = CreateFactory();
		factory.Responder = _ => new HttpResponseMessage(HttpStatusCode.OK)
		{
			Content = new StringContent("{}", Encoding.UTF8, "application/json"),
		};
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var request = new HttpRequestMessage(HttpMethod.Get, "/bff/account/export");
		request.Headers.Add("Cookie", $"{BffAuthenticationDefaults.SessionCookieName}={session.Id}");

		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		Assert.That(response.Content.Headers.ContentDisposition?.FileName, Does.StartWith("openloco-account-export-").And.EndWith(".json"));
		Assert.That(response.Headers.GetValues("X-Content-Type-Options"), Is.EqualTo(new[] { "nosniff" }));
	}

	[Test]
	public async Task Export_ApiFailure_MapsProblemStatus()
	{
		using var factory = CreateFactory();
		factory.Responder = _ => RecordingHandler.Problem("{\"title\":\"Unauthorized\",\"detail\":\"Not signed in\"}", HttpStatusCode.Unauthorized);
		using var client = CreateClient(factory);
		var session = AddSessionFor(factory);
		var request = new HttpRequestMessage(HttpMethod.Get, "/bff/account/export");
		request.Headers.Add("Cookie", $"{BffAuthenticationDefaults.SessionCookieName}={session.Id}");

		using var response = await client.SendAsync(request);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
	}
}

internal sealed class BffEndpointsFactory : WebApplicationFactory<Program>
{
	public const string BffClientId = "objectservice-web-test";
	public const string BffClientSecret = "test-bff-client-secret";

	public Func<HttpRequestMessage, HttpResponseMessage>? Responder { get; set; }

	public RecordingHandler Handler { get; }

	public string ApiPublicBaseUrl { get; set; } = "https://api.test";

	public string EnvironmentName { get; set; } = "Development";

	public DtoServerStatus ServerStatus { get; set; } = new(false, false);

	public IReadOnlyList<HttpRequestMessage> ApiRequests
		=> Handler.Requests.Where(r => !IsLayoutRequest(r)).ToList();

	public BffEndpointsFactory()
	{
		Handler = new RecordingHandler(request =>
			IsLayoutRequest(request)
				? request.RequestUri?.AbsolutePath == "/health"
					? RecordingHandler.Json(new { healthy = true })
					: RecordingHandler.Json(ServerStatus)
				: Responder is not null
					? Responder(request)
					: throw new InvalidOperationException("No API response configured for this test."));
	}

	// The layout renders these on every page, including the re-executed error page, so they are not test-specific calls.
	private static bool IsLayoutRequest(HttpRequestMessage request)
		=> request.RequestUri?.AbsolutePath is "/health" or "/v2/server/status";

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		var internalBase = Uri.TryCreate(ApiPublicBaseUrl, UriKind.Absolute, out var uri)
			? uri
			: new Uri("https://api.test");

		builder.UseEnvironment(EnvironmentName);
		builder.UseSetting("Bff:ApiPublicBaseUrl", ApiPublicBaseUrl);
		builder.UseSetting("BffClient:Id", BffClientId);
		builder.UseSetting("BffClient:Secret", BffClientSecret);
		builder.ConfigureTestServices(services =>
		{
			services.AddHttpClient<ObjectServiceApiClient>()
				.ConfigureHttpClient(client => client.BaseAddress = internalBase)
				.ConfigurePrimaryHttpMessageHandler(() => Handler);
			services.AddHttpClient<BffAccountService>()
				.ConfigureHttpClient(client => client.BaseAddress = internalBase)
				.ConfigurePrimaryHttpMessageHandler(() => Handler);
		});
	}
}
