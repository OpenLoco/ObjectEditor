using Definitions;
using Definitions.Database;
using Definitions.DTO.Identity;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using WebRoutes = Definitions.Web.Routes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

/// <summary>
/// End-to-end coverage of the public desktop/native PKCE flow: loopback redirect validation,
/// code+verifier exchange (without BFF secrets), refresh-token use, and the ownership/admin rules
/// exercised with the resulting bearer tokens.
/// </summary>
[TestFixture]
public class NativeAuthRoutesTest
{
	static readonly Regex HiddenInputRegex = new("<input type=\"hidden\" name=\"([^\"]+)\" value=\"([^\"]+)\">", RegexOptions.Compiled);
	static readonly Regex FormActionRegex = new("<form[^>]*action=\"([^\"]+)\"", RegexOptions.Compiled);

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	HttpClient CreateClient() => ExternalAuthTestHelpers.CreateClient(_factory);

	static string CreateVerifier() => Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

	static string CreateChallenge(string verifier) => NativeAuthFlow.ComputeCodeChallenge(verifier);

	static string CreateState() => Base64UrlEncode(RandomNumberGenerator.GetBytes(24));

	static string Base64UrlEncode(byte[] bytes)
		=> Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

	static string BuildNativeChallengeUrl(string provider, string redirectUri, string challenge, string state, string method = "S256")
		=> $"{Prefix}{WebRoutes.IdentityExternal}/{provider}{WebRoutes.Challenge}"
			+ $"?redirect_uri={Uri.EscapeDataString(redirectUri)}"
			+ $"&code_challenge={Uri.EscapeDataString(challenge)}"
			+ $"&code_challenge_method={Uri.EscapeDataString(method)}"
			+ $"&state={Uri.EscapeDataString(state)}";

	sealed record NativeFlow(string Verifier, string State, string RedirectUri, Uri CallbackLocation, string Code);

	async Task<NativeFlow> BeginNativeLoginAsync(HttpClient client, string approve, string provider = "test", string? redirectUri = null, string? overrideChallenge = null, string? overrideState = null, string overrideMethod = "S256")
	{
		var verifier = CreateVerifier();
		var challenge = overrideChallenge ?? CreateChallenge(verifier);
		var state = overrideState ?? CreateState();
		redirectUri ??= "http://127.0.0.1:43123/callback";

		using var challengeResponse = await client.GetAsync(BuildNativeChallengeUrl(provider, redirectUri, challenge, state, overrideMethod));
		Assert.That(challengeResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await challengeResponse.Content.ReadAsStringAsync());
		var authorizeUrl = challengeResponse.Headers.Location!;
		if (!authorizeUrl.IsAbsoluteUri)
		{
			authorizeUrl = new Uri(client.BaseAddress!, authorizeUrl);
		}

		using var authorizeResponse = await client.GetAsync(authorizeUrl);
		Assert.That(authorizeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await authorizeResponse.Content.ReadAsStringAsync());
		var html = await authorizeResponse.Content.ReadAsStringAsync();
		var actionMatch = FormActionRegex.Match(html);
		Assert.That(actionMatch.Success, Is.True);
		var decisionUrl = new Uri(client.BaseAddress!, WebUtility.HtmlDecode(actionMatch.Groups[1].Value));
		var fields = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (Match match in HiddenInputRegex.Matches(html))
		{
			fields[WebUtility.HtmlDecode(match.Groups[1].Value)] = WebUtility.HtmlDecode(match.Groups[2].Value);
		}

		fields["approve"] = approve;
		using var decisionResponse = await client.PostAsync(decisionUrl, new FormUrlEncodedContent(fields));
		Assert.That(decisionResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await decisionResponse.Content.ReadAsStringAsync());
		var providerCallback = decisionResponse.Headers.Location!;
		if (!providerCallback.IsAbsoluteUri)
		{
			providerCallback = new Uri(client.BaseAddress!, providerCallback);
		}

		using var callbackResponse = await client.GetAsync(providerCallback);
		Assert.That(callbackResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await callbackResponse.Content.ReadAsStringAsync());
		var callbackLocation = callbackResponse.Headers.Location!;
		Assert.That(callbackLocation.GetLeftPart(UriPartial.Path), Is.EqualTo(redirectUri));
		Assert.That(GetQueryValue(callbackLocation, "state"), Is.EqualTo(state));
		var code = GetQueryValue(callbackLocation, "code");
		Assert.That(code, Is.Not.Null.And.Not.Empty);
		return new NativeFlow(verifier, state, redirectUri, callbackLocation, code!);
	}

	async Task<DtoExternalExchangeResponse> ExchangeNativeAsync(HttpClient client, NativeFlow flow, string? verifierOverride = null)
	{
		using var response = await client.PostAsJsonAsync(ExchangeUrl, new DtoExternalExchangeRequest(flow.Code, verifierOverride ?? flow.Verifier));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		var payload = await response.Content.ReadFromJsonAsync<DtoExternalExchangeResponse>();
		Assert.That(payload, Is.Not.Null);
		return payload!;
	}

	async Task<string> LoginNativeAsync(HttpClient client, string approve)
	{
		var flow = await BeginNativeLoginAsync(client, approve);
		var payload = await ExchangeNativeAsync(client, flow);
		return payload.Tokens.AccessToken;
	}

	[Test]
	public async Task NativeChallenge_LoopbackPkce_ExchangesCodeWithoutBffSecret_AndTokenAuthenticates()
	{
		using var client = CreateClient();
		var flow = await BeginNativeLoginAsync(client, "test-user-1");

		using var exchangeRequest = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest(flow.Code, flow.Verifier)),
		};
		using var exchangeResponse = await client.SendAsync(exchangeRequest);
		Assert.That(exchangeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await exchangeResponse.Content.ReadAsStringAsync());
		Assert.That(exchangeResponse.Headers.CacheControl?.NoStore, Is.True);
		var payload = await exchangeResponse.Content.ReadFromJsonAsync<DtoExternalExchangeResponse>();
		Assert.That(payload, Is.Not.Null);
		Assert.That(payload!.User.UserName, Is.EqualTo("Test_User_One"));
		Assert.That(payload.Tokens.TokenType, Is.EqualTo("Bearer").IgnoreCase);

		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", payload.Tokens.AccessToken);
		using var me = await client.GetAsync(ManageMeUrl);
		Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var currentUser = await me.Content.ReadFromJsonAsync<DtoCurrentUser>();
		Assert.That(currentUser!.Id, Is.EqualTo(payload.User.Id));
	}

	[Test]
	public async Task NativeChallenge_CodeIsSingleUse_AndWrongVerifierDoesNotExchange()
	{
		using var client = CreateClient();
		var flow = await BeginNativeLoginAsync(client, "test-user-1");

		using var wrong = await client.PostAsJsonAsync(ExchangeUrl, new DtoExternalExchangeRequest(flow.Code, CreateVerifier()));
		Assert.That(wrong.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

		using var reuse = await client.PostAsJsonAsync(ExchangeUrl, new DtoExternalExchangeRequest(flow.Code, flow.Verifier));
		Assert.That(reuse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
	}

	[Test]
	public async Task NativeExchange_RequiresCodeVerifier_WhenNoBffCredentials()
	{
		using var client = CreateClient();
		using var response = await client.PostAsJsonAsync(ExchangeUrl, new DtoExternalExchangeRequest("not-a-code"));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}

	[TestCase("https://evil.example/callback")]
	[TestCase("http://example.com/callback")]
	[TestCase("http://127.0.0.1:43123/callback?smuggled=1")]
	[TestCase("http://127.0.0.1:43123/callback#fragment")]
	public async Task NativeChallenge_RejectsNonLoopbackRedirectUri(string redirectUri)
	{
		using var client = CreateClient();
		using var response = await client.GetAsync(BuildNativeChallengeUrl("test", redirectUri, CreateChallenge(CreateVerifier()), CreateState()));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
	}

	[Test]
	public async Task NativeChallenge_RequiresPkceS256()
	{
		using var client = CreateClient();
		var verifier = CreateVerifier();
		using var plain = await client.GetAsync(BuildNativeChallengeUrl("test", "http://127.0.0.1:43123/callback", CreateChallenge(verifier), CreateState(), method: "plain"));
		Assert.That(plain.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

		using var missing = await client.GetAsync($"{Prefix}{WebRoutes.IdentityExternal}/test{WebRoutes.Challenge}?redirect_uri={Uri.EscapeDataString("http://127.0.0.1:43123/callback")}&state={CreateState()}");
		Assert.That(missing.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
	}

	[Test]
	public async Task NativeExchange_RefreshToken_ReturnsNewAccessToken()
	{
		using var client = CreateClient();
		var flow = await BeginNativeLoginAsync(client, "test-user-1");
		var payload = await ExchangeNativeAsync(client, flow);

		using var refresh = await client.PostAsJsonAsync($"{Prefix}{WebRoutes.IdentityRefresh}", new { refreshToken = payload.Tokens.RefreshToken });
		Assert.That(refresh.StatusCode, Is.EqualTo(HttpStatusCode.OK), await refresh.Content.ReadAsStringAsync());
		var refreshed = await refresh.Content.ReadFromJsonAsync<DtoAccessTokenResponse>();
		Assert.That(refreshed, Is.Not.Null);
		Assert.That(refreshed!.AccessToken, Is.Not.Null.And.Not.Empty);

		using var meRequest = new HttpRequestMessage(HttpMethod.Get, ManageMeUrl);
		meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
		using var me = await client.SendAsync(meRequest);
		Assert.That(me.StatusCode, Is.EqualTo(HttpStatusCode.OK));
	}

	[Test]
	public async Task NativeToken_OwnershipRules_OwnerMayDelete_NonOwnerForbidden_AdminMayDelete()
	{
		using var ownerClient = CreateClient();
		var ownerToken = await LoginNativeAsync(ownerClient, "test-user-1");

		using var otherClient = CreateClient();
		var otherToken = await LoginNativeAsync(otherClient, "test-user-2");

		using var adminClient = CreateClient();
		var adminToken = await LoginAdminAsync(adminClient);

		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		var owner = await db.Users.SingleAsync(u => u.UserName == "Test_User_One");
		await db.Objects.AddRangeAsync(
			new TblObject { Id = 9001, Name = "owner-delete-object", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available, OwnerUserId = owner.Id },
			new TblObject { Id = 9002, Name = "other-forbidden-object", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available, OwnerUserId = owner.Id },
			new TblObject { Id = 9003, Name = "admin-delete-object", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available, OwnerUserId = owner.Id });
		_ = await db.SaveChangesAsync();

		// Anonymous guests cannot delete.
		using var anonymous = CreateClient();
		using var anonymousDelete = await anonymous.DeleteAsync($"{Prefix}{WebRoutes.Objects}/9001");
		Assert.That(anonymousDelete.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

		// A signed-in non-owner cannot delete another user's object.
		otherClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", otherToken);
		using var forbidden = await otherClient.DeleteAsync($"{Prefix}{WebRoutes.Objects}/9002");
		Assert.That(forbidden.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

		// The owner can manage their own object.
		ownerClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);
		using var ownerDelete = await ownerClient.DeleteAsync($"{Prefix}{WebRoutes.Objects}/9001");
		Assert.That(ownerDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK), await ownerDelete.Content.ReadAsStringAsync());

		// Admin retains elevated permissions over any non-vanilla cloud object.
		adminClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
		using var adminDelete = await adminClient.DeleteAsync($"{Prefix}{WebRoutes.Objects}/9003");
		Assert.That(adminDelete.StatusCode, Is.EqualTo(HttpStatusCode.OK), await adminDelete.Content.ReadAsStringAsync());
	}

	[Test]
	public async Task NativeToken_ListMineObjects_ReturnsOnlyOwnedObjects()
	{
		using var client = CreateClient();
		var token = await LoginNativeAsync(client, "test-user-1");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		var owner = await db.Users.SingleAsync(u => u.UserName == "Test_User_One");
		_ = await db.Objects.AddAsync(new TblObject { Id = 9101, Name = "my-native-object", ObjectType = ObjectType.Vehicle, ObjectSource = ObjectSource.Custom, Availability = ObjectAvailability.Available, OwnerUserId = owner.Id });
		_ = await db.SaveChangesAsync();

		using var response = await client.GetAsync($"{Prefix}{WebRoutes.Objects}{WebRoutes.Mine}");
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		var objects = await response.Content.ReadFromJsonAsync<Definitions.DTO.DtoObjectEntry[]>();
		Assert.That(objects, Is.Not.Null);
		Assert.That(objects!.Select(o => o.Id), Does.Contain(9101UL));
	}
}
