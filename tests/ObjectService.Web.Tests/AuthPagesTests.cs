using System.Net;
using System.Text.RegularExpressions;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class AuthPagesTests
{
	private static readonly DtoExternalProviderDescriptor[] DiscordAndTestProviders =
	[
		new("discord", "Discord"),
		new("test", "Test Provider (Development)"),
	];

	private static BffEndpointsFactory CreateFactory(Func<HttpRequestMessage, HttpResponseMessage>? responder = null)
	{
		var factory = new BffEndpointsFactory();
		factory.Responder = responder ?? (request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/providers" => RecordingHandler.Json(DiscordAndTestProviders),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		return factory;
	}

	private static HttpClient CreateClient(BffEndpointsFactory factory)
		=> factory.CreateClient(new WebApplicationFactoryClientOptions
		{
			AllowAutoRedirect = false,
			BaseAddress = new Uri("https://localhost"),
		});

	private static async Task<string> GetHtmlAsync(BffEndpointsFactory factory, string url)
	{
		using var client = CreateClient(factory);
		using var response = await client.GetAsync(url);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"GET {url}");
		return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
	}

	private static void AssertRedirect(HttpResponseMessage response, string expectedLocation)
	{
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location, Is.Not.Null);
		Assert.That(response.Headers.Location!.IsAbsoluteUri, Is.True);
		Assert.That(response.Headers.Location.OriginalString, Is.EqualTo("https://localhost" + expectedLocation));
	}

	[TestCase("/account/register", "/account/login?mode=register")]
	[TestCase("/account/register?returnUrl=%2Fobjects%3Fpage%3D2", "/account/login?mode=register&returnUrl=%2Fobjects%3Fpage%3D2")]
	[TestCase("/account/register?returnUrl=//evil.example/phish", "/account/login?mode=register")]
	public async Task RegisterRoute_RedirectsToUnifiedAuthInRegisterMode(string url, string expectedLocation)
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.GetAsync(url);

		AssertRedirect(response, expectedLocation);
	}

	[TestCase("/dev/quick-login", "/account/login?mode=login")]
	[TestCase("/dev/quick-login?returnUrl=%2Fobjects%3Fpage%3D2", "/account/login?mode=login&returnUrl=%2Fobjects%3Fpage%3D2")]
	[TestCase("/dev/quick-login?error=Dev%20login%20unavailable", "/account/login?mode=login&error=dev_login_failed&devError=Dev%20login%20unavailable")]
	[TestCase("/dev/quick-login?returnUrl=//evil.example/phish", "/account/login?mode=login")]
	public async Task QuickLoginRoute_RedirectsToUnifiedAuth(string url, string expectedLocation)
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.GetAsync(url);

		AssertRedirect(response, expectedLocation);
	}

	[Test]
	public async Task LoginPage_RendersUnifiedAuthWithDiscordAndLocalForm()
	{
		using var factory = CreateFactory();

		var html = await GetHtmlAsync(factory, "/account/login?returnUrl=%2Fobjects");

		Assert.That(html, Does.Contain("Login with Discord"));
		Assert.That(html, Does.Contain("action=\"/bff/auth/discord/start\""));
		Assert.That(html, Does.Contain("name=\"returnUrl\" value=\"/objects\""));
		Assert.That(html, Does.Contain("class=\"btn btn--primary btn--block auth-provider auth-provider--discord\""));
		Assert.That(html, Does.Contain("Continue with Test Provider (Development)"));
		Assert.That(html, Does.Contain("class=\"btn btn--secondary btn--block auth-provider\""));
		Assert.That(html, Does.Contain("href=\"/account/login?mode=register&returnUrl=%2Fobjects\""));
		Assert.That(html, Does.Contain("Log in with email"));
		Assert.That(html, Does.Contain("Create account"));
		Assert.That(html, Does.Contain("href=\"/account/forgot-password\""));
		Assert.That(html, Does.Contain("id=\"loginEmail\""));
		Assert.That(html, Does.Contain("type=\"email\""));
		Assert.That(html, Does.Contain("autocomplete=\"current-password\""));
		Assert.That(Regex.IsMatch(html, "class=\"btn btn--secondary btn--block\" type=\"submit\"[^>]*>Log in</button>"), Is.True);
		Assert.That(html, Does.Contain("Log in as developer"));
		Assert.That(html, Does.Contain("action=\"/bff/dev-login\""));
		Assert.That(html, Does.Not.Contain("href=\"/dev/quick-login\""));
		Assert.That(html, Does.Not.Contain("Dev Login"));
		Assert.That(html, Does.Not.Contain("href=\"/account/register\""));
		Assert.That(html.IndexOf("Login with Discord", StringComparison.Ordinal), Is.LessThan(html.IndexOf("auth-tabs", StringComparison.Ordinal)));
		Assert.That(html.IndexOf("Login with Discord", StringComparison.Ordinal), Is.LessThan(html.IndexOf("id=\"loginEmail\"", StringComparison.Ordinal)));
	}

	[Test]
	public async Task LoginPage_OrdersDiscordFirstRegardlessOfProviderOrder()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/providers" => RecordingHandler.Json(new[]
			{
				new DtoExternalProviderDescriptor("test", "Test Provider (Development)"),
				new DtoExternalProviderDescriptor("discord", "Discord"),
			}),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});

		var html = await GetHtmlAsync(factory, "/account/login");

		Assert.That(html.IndexOf("Login with Discord", StringComparison.Ordinal), Is.LessThan(html.IndexOf("Continue with Test Provider (Development)", StringComparison.Ordinal)));
	}

	[Test]
	public async Task LoginPage_RegisterMode_ShowsIntegratedRegistration()
	{
		using var factory = CreateFactory();

		var html = await GetHtmlAsync(factory, "/account/login?mode=register&returnUrl=%2Fobjects");

		Assert.That(html, Does.Contain("Sign up with Discord"));
		Assert.That(html, Does.Contain("action=\"/bff/auth/discord/start\""));
		Assert.That(html, Does.Contain("Sign up with Test Provider (Development)"));
		Assert.That(html, Does.Contain("name=\"returnUrl\" value=\"/objects\""));
		Assert.That(html, Does.Contain("creates your account automatically"));
		Assert.That(html, Does.Contain("id=\"registerUserName\""));
		Assert.That(html, Does.Contain("id=\"registerEmail\""));
		Assert.That(html, Does.Contain("id=\"registerPassword\""));
		Assert.That(html, Does.Contain("id=\"registerConfirmPassword\""));
		Assert.That(html, Does.Contain("href=\"/account/login?returnUrl=%2Fobjects\""));
		Assert.That(html, Does.Contain("Log in with email"));
		Assert.That(html, Does.Not.Contain("id=\"loginEmail\""));
		Assert.That(html.IndexOf("Sign up with Discord", StringComparison.Ordinal), Is.LessThan(html.IndexOf("auth-tabs", StringComparison.Ordinal)));
	}

	[Test]
	public async Task LoginPage_Production_HidesDevelopmentLogin()
	{
		using var factory = CreateFactory();
		factory.EnvironmentName = "Production";

		var html = await GetHtmlAsync(factory, "/account/login");

		Assert.That(html, Does.Contain("Login with Discord"));
		Assert.That(html, Does.Not.Contain("/bff/dev-login"));
		Assert.That(html, Does.Not.Contain("Log in as developer"));
		Assert.That(html, Does.Not.Contain("href=\"/dev/quick-login\""));
		Assert.That(html, Does.Not.Contain("href=\"/account/register\""));
	}

	[TestCase("access_denied", "Sign-in was cancelled.")]
	[TestCase("oauth_failed", "Unable to sign in with that provider. Please try again.")]
	[TestCase("readonly_admin_only", "The server is in read-only mode. Only administrators can sign in right now.")]
	[TestCase("dev_login_failed&devError=Dev%20login%20unavailable", "Dev login unavailable")]
	public async Task LoginPage_ShowsAuthErrors(string errorQuery, string expectedMessage)
	{
		using var factory = CreateFactory();

		var html = await GetHtmlAsync(factory, $"/account/login?error={errorQuery}");

		Assert.That(html, Does.Contain("alert--error"));
		Assert.That(html, Does.Contain(expectedMessage));
	}

	[Test]
	public async Task LoginPage_NonLocalReturnUrl_FallsBackToManagePage()
	{
		using var factory = CreateFactory();

		var html = await GetHtmlAsync(factory, "/account/login?returnUrl=//evil.example/phish");

		Assert.That(html, Does.Contain("name=\"returnUrl\" value=\"/account/manage\""));
		Assert.That(html, Does.Contain("href=\"/account/login?mode=register\""));
		Assert.That(html, Does.Not.Contain("value=\"//evil.example/phish\""));
		Assert.That(html, Does.Not.Contain("href=\"/account/login?returnUrl=//evil.example/phish\""));
	}

	[Test]
	public async Task LoginPage_ReadOnlyMode_AllowsAdminSignInButDisablesRegistration()
	{
		using var factory = CreateFactory();
		factory.ServerStatus = new DtoServerStatus(FrontendReadOnly: true, BackendReadOnly: false);

		var html = await GetHtmlAsync(factory, "/account/login");

		Assert.That(html, Does.Contain("The server is in read-only mode."));
		Assert.That(html, Does.Contain("Only administrators can sign in while read-only mode is enabled."));
		Assert.That(Regex.IsMatch(html, "auth-provider--discord[^>]*\\bdisabled\\b"), Is.False, "administrators may need an external provider to sign in");
		Assert.That(Regex.IsMatch(html, "<button[^>]*\\bdisabled\\b[^>]*>Log in</button>"), Is.False, "admin email login must stay enabled");
		Assert.That(Regex.IsMatch(html, "<button[^>]*\\bdisabled\\b[^>]*>Log in as developer</button>"), Is.False);

		var registerHtml = await GetHtmlAsync(factory, "/account/login?mode=register");
		Assert.That(registerHtml, Does.Contain("Registration is not available right now."));
		Assert.That(Regex.IsMatch(registerHtml, "auth-provider--discord[^>]*\\bdisabled\\b"), Is.True);
		Assert.That(Regex.IsMatch(registerHtml, "<button[^>]*\\bdisabled\\b[^>]*>Create account</button>"), Is.True);
	}

	static async Task<(HttpResponseMessage Response, BffSessionStore Store)> PostLoginAsync(BffEndpointsFactory factory, HttpClient client)
	{
		using var getResponse = await client.GetAsync("/account/login?returnUrl=%2Fobjects");
		Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var html = WebUtility.HtmlDecode(await getResponse.Content.ReadAsStringAsync());
		var tokenMatch = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"");
		Assert.That(tokenMatch.Success, Is.True);
		var cookies = getResponse.Headers.TryGetValues("Set-Cookie", out var setCookies)
			? string.Join("; ", setCookies.Select(c => c.Split(';', 2)[0]))
			: string.Empty;

		using var request = new HttpRequestMessage(HttpMethod.Post, "/account/login?returnUrl=%2Fobjects")
		{
			Content = new FormUrlEncodedContent(new Dictionary<string, string>
			{
				["_handler"] = "login",
				["__RequestVerificationToken"] = tokenMatch.Groups[1].Value,
				["LoginInput.Email"] = "login@example.com",
				["LoginInput.Password"] = "secret123",
			}),
		};
		request.Headers.Add("Cookie", cookies);

		var response = await client.SendAsync(request);
		return (response, factory.Services.GetRequiredService<BffSessionStore>());
	}

	[Test]
	public async Task LoginPost_ReadOnlyMode_RejectsNonAdminAndClearsSession()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/providers" => RecordingHandler.Json(DiscordAndTestProviders),
			"/v2/identity/login" => RecordingHandler.Json(new TokenResponse("Bearer", "api-token", 3600, "api-refresh")),
			"/v2/identity/manage/me" => RecordingHandler.Json(TestFactory.User(userName: "regular")),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		factory.ServerStatus = new DtoServerStatus(FrontendReadOnly: true, BackendReadOnly: false);
		using var client = CreateClient(factory);

		var (response, store) = await PostLoginAsync(factory, client);

		using (response)
		{
			Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), "non-admin sign-in is rejected without redirecting");
			var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
			Assert.That(html, Does.Contain("Only administrators can sign in right now."));
			Assert.That(store.Count, Is.EqualTo(0), "no session must be created for a non-admin in read-only mode");
		}
	}

	[Test]
	public async Task LoginPost_ReadOnlyMode_AllowsAdminSignIn()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/providers" => RecordingHandler.Json(DiscordAndTestProviders),
			"/v2/identity/login" => RecordingHandler.Json(new TokenResponse("Bearer", "api-token", 3600, "api-refresh")),
			"/v2/identity/manage/me" => RecordingHandler.Json(TestFactory.User(userName: "admin", roles: ["Admin"])),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		factory.ServerStatus = new DtoServerStatus(FrontendReadOnly: true, BackendReadOnly: false);
		using var client = CreateClient(factory);

		var (response, store) = await PostLoginAsync(factory, client);

		using (response)
		{
			AssertRedirect(response, "/objects");
			Assert.That(store.Count, Is.EqualTo(1), "an administrator must always be able to sign in and turn read-only mode off");
		}
	}

	[Test]
	public async Task LoginPage_RegisterPost_AutoLogsInAndRedirectsToReturnUrl()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/providers" => RecordingHandler.Json(DiscordAndTestProviders),
			"/v2/identity/register" => new HttpResponseMessage(HttpStatusCode.OK),
			"/v2/identity/login" => RecordingHandler.Json(new TokenResponse("Bearer", "api-token", 3600, "api-refresh")),
			"/v2/identity/manage/me" => RecordingHandler.Json(TestFactory.User(userName: "newuser")),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		using var client = CreateClient(factory);

		using var getResponse = await client.GetAsync("/account/login?mode=register&returnUrl=%2Fobjects");
		Assert.That(getResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var html = WebUtility.HtmlDecode(await getResponse.Content.ReadAsStringAsync());
		var tokenMatch = Regex.Match(html, "name=\"__RequestVerificationToken\" value=\"([^\"]+)\"");
		Assert.That(tokenMatch.Success, Is.True);
		var cookies = getResponse.Headers.TryGetValues("Set-Cookie", out var setCookies)
			? string.Join("; ", setCookies.Select(c => c.Split(';', 2)[0]))
			: string.Empty;

		using var postRequest = new HttpRequestMessage(HttpMethod.Post, "/account/login?mode=register&returnUrl=%2Fobjects")
		{
			Content = new FormUrlEncodedContent(new Dictionary<string, string>
			{
				["_handler"] = "register",
				["__RequestVerificationToken"] = tokenMatch.Groups[1].Value,
				["RegisterInput.UserName"] = "newuser",
				["RegisterInput.Email"] = "new@example.com",
				["RegisterInput.Password"] = "secret123",
				["RegisterInput.ConfirmPassword"] = "secret123",
			}),
		};
		postRequest.Headers.Add("Cookie", cookies);

		using var response = await client.SendAsync(postRequest);

		AssertRedirect(response, "/objects");
		Assert.That(factory.Services.GetRequiredService<BffSessionStore>().Count, Is.EqualTo(1));
		var statusCookie = response.Headers.TryGetValues("Set-Cookie", out var postCookies)
			? postCookies.SingleOrDefault(c => c.StartsWith(IdentityRedirectManager.StatusCookieName + "=", StringComparison.Ordinal))
			: null;
		Assert.That(statusCookie, Is.Not.Null);
		var payload = Uri.UnescapeDataString(statusCookie!.Split(';', 2)[0].Split('=', 2)[1]);
		Assert.That(payload, Is.EqualTo("s:Registration successful! You are now logged in."));
	}

	[Test]
	public async Task Header_ShowsSingleLoginEntryPoint()
	{
		using var factory = CreateFactory();

		var html = await GetHtmlAsync(factory, "/status");

		Assert.That(html, Does.Contain("href=\"/account/login?returnUrl=%2Fstatus\">Log in</a>"));
		Assert.That(html, Does.Not.Contain("href=\"/account/register\""));
		Assert.That(html, Does.Not.Contain("href=\"/dev/quick-login\""));
		Assert.That(html, Does.Not.Contain("Dev Login"));

		var accountAreaStart = html.IndexOf("account-area", StringComparison.Ordinal);
		Assert.That(accountAreaStart, Is.GreaterThanOrEqualTo(0));
		var accountAreaEnd = html.IndexOf("</div>", accountAreaStart, StringComparison.Ordinal);
		var accountArea = html[accountAreaStart..accountAreaEnd];
		Assert.That(Regex.Matches(accountArea, "<a\\b").Count, Is.EqualTo(1));
		Assert.That(accountArea, Does.Not.Contain("Register"));
	}
}
