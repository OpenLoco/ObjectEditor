using Definitions.Database;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

/// <summary>
/// End-to-end HTTP coverage of the external OAuth2 sign-in flow using the Development/Testing stub
/// provider: challenge, authorize/decision, callback, the BFF handoff exchange and account linking.
/// </summary>
[TestFixture]
public class ExternalAuthRoutesTest
{
	static readonly Regex HiddenInputRegex = new("<input type=\\\"hidden\\\" name=\\\"([^\\\"]+)\\\" value=\\\"([^\\\"]+)\\\">", RegexOptions.Compiled);
	static readonly Regex FormActionRegex = new("<form[^>]*action=\\\"([^\\\"]+)\\\"", RegexOptions.Compiled);

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	HttpClient CreateClient() => ExternalAuthTestHelpers.CreateClient(_factory);

	Task<HttpResponseMessage> CompleteAuthorizeAsync(HttpClient client, string startUrl, string? approve = "test-user-1", bool deny = false) =>
		ExternalAuthTestHelpers.CompleteAuthorizeAsync(client, startUrl, approve, deny);

	Task<string> LoginWithStubAsync(HttpClient client, string approve = "test-user-1") =>
		ExternalAuthTestHelpers.LoginWithStubAsync(client, approve);

	Task<string> RegisterAndLoginLocalAsync(HttpClient client, string userName, string? email = null) =>
		ExternalAuthTestHelpers.RegisterAndLoginLocalAsync(client, userName, email);

	[Test]
	public async Task Providers_Anonymous_ListsTestProviderWithoutCaching()
	{
		using var client = CreateClient();
		using var response = await client.GetAsync(Prefix + Definitions.Web.Routes.IdentityExternalProviders);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		var providers = await response.Content.ReadFromJsonAsync<DtoExternalProviderDescriptor[]>();
		Assert.That(providers, Is.Not.Null);
		Assert.That(providers!.Select(p => p.Provider), Does.Contain(ExternalAuthConstants.LoginProviderTest));
		Assert.That(providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest).DisplayName, Is.EqualTo("Test Provider (Development)"));
	}

	[Test]
	public async Task LoginFlow_ApprovedIdentity_IssuesSingleUseHandoffCodeForBffExchange()
	{
		using var client = CreateClient();

		using var callback = await CompleteAuthorizeAsync(client, ChallengeUrl, "test-user-1");
		Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var location = callback.Headers.Location!;
		Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffCallbackUri));
		var code = GetQueryValue(location, "code");
		Assert.That(code, Is.Not.Null.And.Not.Empty);

		var (accessToken, exchange) = await ExchangeAsync(client, code);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(exchange.User.UserName, Is.EqualTo("Test_User_One"));
			Assert.That(exchange.User.Email, Is.Empty, "External-only users must not have a stored email");
			Assert.That(exchange.User.EmailIsConfirmed, Is.False);
			Assert.That(exchange.User.Roles, Is.Empty);
			Assert.That(exchange.User.LinkedAuthors, Is.Empty);
			Assert.That(exchange.Tokens.TokenType, Is.EqualTo("Bearer").IgnoreCase);
		}

		// The exchanged access token authenticates subsequent API calls as the provisioned user.
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
		using var me = await client.GetAsync(ManageMeUrl);
		Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var currentUser = await me.Content.ReadFromJsonAsync<DtoCurrentUser>();
		Assert.That(currentUser, Is.Not.Null);
		Assert.That(currentUser!.Id, Is.EqualTo(exchange.User.Id));

		// Handoff codes are single use.
		client.DefaultRequestHeaders.Authorization = null;
		var reuseRequest = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest(code)),
		};
		reuseRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ExternalAuthIntegrationFactory.BffClientId}:{ExternalAuthIntegrationFactory.BffClientSecret}")));
		using var reuse = await client.SendAsync(reuseRequest);
		Assert.That(reuse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

		// Only the provider key is stored against the account; no provider profile or tokens are retained.
		using var scope = _factory.Services.CreateScope();
		var userManager = scope.ServiceProvider.GetRequiredService<UserManager<Definitions.Database.TblUser>>();
		var user = await userManager.FindByIdAsync(Convert.ToString(exchange.User.Id, System.Globalization.CultureInfo.InvariantCulture));
		Assert.That(user, Is.Not.Null);
		Assert.That(user!.Email, Is.Null);
		var logins = await userManager.GetLoginsAsync(user);
		Assert.That(logins, Has.Count.EqualTo(1));
		Assert.That(logins[0].LoginProvider, Is.EqualTo(ExternalAuthConstants.LoginProviderTest));
		Assert.That(logins[0].ProviderKey, Is.EqualTo("test-user-1"));
	}

	[Test]
	public async Task LoginFlow_SecondSignInWithSameProviderIdentity_ReturnsSameUser()
	{
		using var first = CreateClient();
		var firstToken = await LoginWithStubAsync(first, "test-user-1");
		first.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", firstToken);
		var firstUser = await first.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);

		using var second = CreateClient();
		var secondToken = await LoginWithStubAsync(second, "test-user-1");
		second.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secondToken);
		var secondUser = await second.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);

		Assert.That(firstUser, Is.Not.Null);
		Assert.That(secondUser, Is.Not.Null);
		Assert.That(secondUser!.Id, Is.EqualTo(firstUser!.Id));
	}

	[Test]
	public async Task LoginFlow_WhenFrontendReadOnly_DoesNotProvisionButAllowsAlreadyLinkedAdmin()
	{
		// Link and promote an administrator identity while the service is still writable.
		using var adminClient = CreateClient();
		var adminToken = await LoginWithStubAsync(adminClient, "test-user-1");
		adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
		var me = await adminClient.GetFromJsonAsync<DtoCurrentUser>(ManageMeUrl);
		Assert.That(me, Is.Not.Null);

		using (var scope = _factory.Services.CreateScope())
		{
			var userManager = scope.ServiceProvider.GetRequiredService<UserManager<TblUser>>();
			var user = await userManager.FindByIdAsync(Convert.ToString(me!.Id, System.Globalization.CultureInfo.InvariantCulture));
			Assert.That(user, Is.Not.Null);
			var added = await userManager.AddToRoleAsync(user!, "Admin");
			Assert.That(added.Succeeded, Is.True, string.Join("; ", added.Errors.Select(e => e.Description)));
		}

		using var anon = CreateClient();
		using var systemAdmin = ExternalAuthTestHelpers.CreateClient(_factory, await LoginAdminAsync(anon));
		using (var enable = await systemAdmin.PutAsJsonAsync(
			Definitions.Web.Routes.Prefix + Definitions.Web.Routes.ServerSettings,
			new DtoServerSettingsUpdate(FrontendReadOnly: true, BackendReadOnly: null, MaintenanceMessage: null)))
		{
			Assert.That(enable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await enable.Content.ReadAsStringAsync());
		}

		// A brand new external identity must be rejected without creating an account.
		using var newUserClient = CreateClient();
		using (var denied = await CompleteAuthorizeAsync(newUserClient, ChallengeUrl, "test-user-2"))
		{
			Assert.That(denied.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
			var location = denied.Headers.Location!;
			Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffCallbackUri));
			Assert.That(GetQueryValue(location, ExternalAuthConstants.ErrorQueryKey), Is.EqualTo("readonly_admin_only"));
			Assert.That(GetQueryValue(location, "code"), Is.Null);
		}

		using (var scope = _factory.Services.CreateScope())
		{
			var userManager = scope.ServiceProvider.GetRequiredService<UserManager<TblUser>>();
			Assert.That(await userManager.FindByLoginAsync(ExternalAuthConstants.LoginProviderTest, "test-user-2"), Is.Null);
		}

		// The already-linked administrator can still sign in.
		using var adminAgain = CreateClient();
		using (var allowed = await CompleteAuthorizeAsync(adminAgain, ChallengeUrl, "test-user-1"))
		{
			Assert.That(allowed.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
			var location = allowed.Headers.Location!;
			Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffCallbackUri));
			Assert.That(GetQueryValue(location, ExternalAuthConstants.ErrorQueryKey), Is.Null);
			Assert.That(GetQueryValue(location, "code"), Is.Not.Null.And.Not.Empty);
		}
	}

	[Test]
	public async Task LoginFlow_DeniedConsent_RedirectsToBffWithAccessDenied()
	{
		using var client = CreateClient();

		using var callback = await CompleteAuthorizeAsync(client, ChallengeUrl, deny: true);

		Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var location = callback.Headers.Location!;
		Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffCallbackUri));
		Assert.That(GetQueryValue(location, ExternalAuthConstants.ErrorQueryKey), Is.EqualTo("access_denied"));
		Assert.That(GetQueryValue(location, "code"), Is.Null);
	}

	[Test]
	public async Task Callback_WithoutCorrelationCookie_RedirectsToBffWithOAuthFailed()
	{
		using var initiator = CreateClient();
		var challenge = await initiator.GetAsync(ChallengeUrl);
		Assert.That(challenge.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var authorizeUrl = challenge.Headers.Location!;
		if (!authorizeUrl.IsAbsoluteUri)
		{
			authorizeUrl = new Uri(initiator.BaseAddress!, authorizeUrl);
		}

		var authorizeResponse = await initiator.GetAsync(authorizeUrl);
		var html = await authorizeResponse.Content.ReadAsStringAsync();
		var actionMatch = FormActionRegex.Match(html);
		var fields = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (Match match in HiddenInputRegex.Matches(html))
		{
			fields[System.Net.WebUtility.HtmlDecode(match.Groups[1].Value)] = System.Net.WebUtility.HtmlDecode(match.Groups[2].Value);
		}
		fields["approve"] = "test-user-1";
		var decision = await initiator.PostAsync(new Uri(initiator.BaseAddress!, System.Net.WebUtility.HtmlDecode(actionMatch.Groups[1].Value)), new FormUrlEncodedContent(fields));
		Assert.That(decision.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var callbackUrl = decision.Headers.Location!;
		if (!callbackUrl.IsAbsoluteUri)
		{
			callbackUrl = new Uri(initiator.BaseAddress!, callbackUrl);
		}

		// A different browser (no correlation cookie) replaying the callback must fail closed.
		using var attacker = CreateClient();
		using var callback = await attacker.GetAsync(callbackUrl);

		Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var location = callback.Headers.Location!;
		Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffCallbackUri));
		Assert.That(GetQueryValue(location, ExternalAuthConstants.ErrorQueryKey), Is.EqualTo("oauth_failed"));
		Assert.That(GetQueryValue(location, "code"), Is.Null);
	}

	[Test]
	public async Task Challenge_UnknownProvider_ReturnsNotFound()
	{
		using var client = CreateClient();
		using var response = await client.GetAsync(Prefix + Definitions.Web.Routes.IdentityExternal + "/not-a-provider" + Definitions.Web.Routes.Challenge);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}

	[Test]
	public async Task Exchange_RequiresConfidentialBffClientCredentials()
	{
		using var client = CreateClient();

		var anonymous = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest("some-code")),
		};
		using var noCredentials = await client.SendAsync(anonymous);
		Assert.That(noCredentials.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		var wrongRequest = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest("some-code")),
		};
		wrongRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ExternalAuthIntegrationFactory.BffClientId}:wrong-secret")));
		using var wrongSecret = await client.SendAsync(wrongRequest);
		Assert.That(wrongSecret.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		var malformedRequest = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest("some-code")),
		};
		malformedRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", "not-base64");
		using var malformed = await client.SendAsync(malformedRequest);
		Assert.That(malformed.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		// Valid client but an empty/unknown code is a bad request, not an auth failure.
		var emptyCodeRequest = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest(string.Empty)),
		};
		emptyCodeRequest.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ExternalAuthIntegrationFactory.BffClientId}:{ExternalAuthIntegrationFactory.BffClientSecret}")));
		using var emptyCode = await client.SendAsync(emptyCodeRequest);
		Assert.That(emptyCode.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
	}

	[Test]
	public async Task LinkFlow_AuthenticatedLocalUser_CanLinkAndUnlinkTestProvider()
	{
		using var client = CreateClient();
		var token = await RegisterAndLoginLocalAsync(client, "linkowner");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		// Before linking: provider is not connected.
		var before = await client.GetFromJsonAsync<DtoAccountProviders>(ManageProvidersUrl);
		Assert.That(before, Is.Not.Null);
		Assert.That(before!.HasLocalPassword, Is.True);
		var beforeTest = before.Providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest);
		Assert.That(beforeTest.IsLinked, Is.False);
		Assert.That(beforeTest.CanUnlink, Is.False);

		using var linkStart = await client.PostAsync(LinkUrl, content: null);
		Assert.That(linkStart.StatusCode, Is.EqualTo(HttpStatusCode.OK), await linkStart.Content.ReadAsStringAsync());
		var challenge = await linkStart.Content.ReadFromJsonAsync<DtoExternalLinkChallenge>();
		Assert.That(challenge, Is.Not.Null);
		Assert.That(challenge!.ChallengeUrl, Does.StartWith(ChallengeUrl + "?ticket="));

		using var callback = await CompleteAuthorizeAsync(client, challenge.ChallengeUrl, "test-user-2");
		Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var manageUri = new Uri(ExternalAuthIntegrationFactory.BffManageUri);
		Assert.That(callback.Headers.Location!.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffManageUri));
		Assert.That(GetQueryValue(callback.Headers.Location!, ExternalAuthConstants.LinkedQueryKey), Is.EqualTo(ExternalAuthConstants.LoginProviderTest));
		Assert.That(GetQueryValue(callback.Headers.Location!, ExternalAuthConstants.LinkErrorQueryKey), Is.Null);

		// After linking: provider shows as connected and can be unlinked because a local password exists.
		var after = await client.GetFromJsonAsync<DtoAccountProviders>(ManageProvidersUrl);
		var afterTest = after!.Providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest);
		Assert.That(afterTest.IsLinked, Is.True);
		Assert.That(afterTest.CanUnlink, Is.True);

		// Replaying the single-use link ticket redirects with an expiry error.
		using var replay = await client.GetAsync(challenge.ChallengeUrl);
		Assert.That(replay.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(replay.Headers.Location!.GetLeftPart(UriPartial.Path), Is.EqualTo(manageUri.GetLeftPart(UriPartial.Path)));
		Assert.That(GetQueryValue(replay.Headers.Location!, ExternalAuthConstants.LinkErrorQueryKey), Is.EqualTo("expired"));

		using var unlink = await client.DeleteAsync($"{ManageProvidersUrl}/{ExternalAuthConstants.LoginProviderTest}");
		Assert.That(unlink.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));

		var unlinked = await client.GetFromJsonAsync<DtoAccountProviders>(ManageProvidersUrl);
		var unlinkedTest = unlinked!.Providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest);
		Assert.That(unlinkedTest.IsLinked, Is.False);
		Assert.That(unlinkedTest.CanUnlink, Is.False);

		// Unlinking a provider that is not connected (or unknown) is a not-found.
		using var unlinkAgain = await client.DeleteAsync($"{ManageProvidersUrl}/{ExternalAuthConstants.LoginProviderTest}");
		Assert.That(unlinkAgain.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using var unlinkUnknown = await client.DeleteAsync($"{ManageProvidersUrl}/not-a-provider");
		Assert.That(unlinkUnknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}

	[Test]
	public async Task LinkFlow_IdentityAlreadyLinkedToAnotherAccount_RedirectsWithLinkError()
	{
		using var firstClient = CreateClient();
		var firstToken = await RegisterAndLoginLocalAsync(firstClient, "firstlinker");
		firstClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", firstToken);
		using var firstLink = await firstClient.PostAsync(LinkUrl, content: null);
		var firstChallenge = await firstLink.Content.ReadFromJsonAsync<DtoExternalLinkChallenge>();
		using var firstCallback = await CompleteAuthorizeAsync(firstClient, firstChallenge!.ChallengeUrl, "test-user-1");
		Assert.That(GetQueryValue(firstCallback.Headers.Location!, ExternalAuthConstants.LinkedQueryKey), Is.EqualTo(ExternalAuthConstants.LoginProviderTest));

		// A different login user cannot claim an identity that is already linked.
		using var secondClient = CreateClient();
		var secondToken = await RegisterAndLoginLocalAsync(secondClient, "secondlinker");
		secondClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", secondToken);
		using var secondLink = await secondClient.PostAsync(LinkUrl, content: null);
		var secondChallenge = await secondLink.Content.ReadFromJsonAsync<DtoExternalLinkChallenge>();
		using var secondCallback = await CompleteAuthorizeAsync(secondClient, secondChallenge!.ChallengeUrl, "test-user-1");
		Assert.That(secondCallback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(secondCallback.Headers.Location!.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffManageUri));
		Assert.That(GetQueryValue(secondCallback.Headers.Location!, ExternalAuthConstants.LinkErrorQueryKey), Is.EqualTo("linked"));

		var secondProviders = await secondClient.GetFromJsonAsync<DtoAccountProviders>(ManageProvidersUrl);
		Assert.That(secondProviders!.Providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest).IsLinked, Is.False);
	}

	[Test]
	public async Task LinkFlow_DeniedConsent_RedirectsWithLinkError()
	{
		using var client = CreateClient();
		var token = await RegisterAndLoginLocalAsync(client, "denylinker");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		using var linkStart = await client.PostAsync(LinkUrl, content: null);
		var challenge = await linkStart.Content.ReadFromJsonAsync<DtoExternalLinkChallenge>();

		using var callback = await CompleteAuthorizeAsync(client, challenge!.ChallengeUrl, deny: true);

		Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(callback.Headers.Location!.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffManageUri));
		Assert.That(GetQueryValue(callback.Headers.Location!, ExternalAuthConstants.LinkErrorQueryKey), Is.EqualTo("failed"));
	}

	[Test]
	public async Task LinkFlow_RequiresAuthentication_AndKnownProvider()
	{
		using var client = CreateClient();

		using var anonymousLink = await client.PostAsync(LinkUrl, content: null);
		Assert.That(anonymousLink.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		var token = await RegisterAndLoginLocalAsync(client, "unknownprovideruser");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
		using var unknown = await client.PostAsync(Prefix + Definitions.Web.Routes.IdentityExternal + "/not-a-provider" + Definitions.Web.Routes.Link, content: null);
		Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}

	[Test]
	public async Task ExternalOnlyUser_CannotUnlinkLastSignInMethod()
	{
		using var client = CreateClient();
		var token = await LoginWithStubAsync(client, "test-user-2");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		var providers = await client.GetFromJsonAsync<DtoAccountProviders>(ManageProvidersUrl);
		Assert.That(providers, Is.Not.Null);
		Assert.That(providers!.HasLocalPassword, Is.False);
		var test = providers.Providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest);
		Assert.That(test.IsLinked, Is.True);
		Assert.That(test.CanUnlink, Is.False);

		using var unlink = await client.DeleteAsync($"{ManageProvidersUrl}/{ExternalAuthConstants.LoginProviderTest}");
		Assert.That(unlink.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

		// The account is still able to sign in with the provider afterwards.
		var after = await client.GetFromJsonAsync<DtoAccountProviders>(ManageProvidersUrl);
		Assert.That(after!.Providers.Single(p => p.Provider == ExternalAuthConstants.LoginProviderTest).IsLinked, Is.True);
	}

	[Test]
	public async Task ManageProviders_RequiresAuthentication()
	{
		using var client = CreateClient();

		using var get = await client.GetAsync(ManageProvidersUrl);
		Assert.That(get.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		using var delete = await client.DeleteAsync($"{ManageProvidersUrl}/{ExternalAuthConstants.LoginProviderTest}");
		Assert.That(delete.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}

	[Test]
	public void Startup_TestProviderEnabledOutsideDevelopmentOrTesting_IsRejected()
	{
		AssertStartupRejected(
			new ProductionExternalAuthTestProviderFactory(),
			"ExternalAuth:TestProvider:Enabled is only permitted in the Development or Testing environment.");
	}

	[Test]
	public void Startup_ExternalAuthEnabledWithoutBffClientCredentials_IsRejected()
	{
		AssertStartupRejected(
			new ExternalAuthUnconfiguredBffFactory(),
			"External authentication is enabled but BffClient:Id and BffClient:Secret are not configured");
	}
}

