using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using NUnit.Framework;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tests.ObjectServiceIntegrationTests.Routes;

/// <summary>
/// Shared HTTP helpers for driving the authentication, account and ownership routes against the
/// Development/Testing stub OAuth provider without real Discord credentials.
/// </summary>
internal static class ExternalAuthTestHelpers
{
	public const string Prefix = "/v2";
	public const string ChallengeUrl = Prefix + Definitions.Web.Routes.IdentityExternal + "/test" + Definitions.Web.Routes.Challenge;
	public const string LinkUrl = Prefix + Definitions.Web.Routes.IdentityExternal + "/test" + Definitions.Web.Routes.Link;
	public const string ExchangeUrl = Prefix + Definitions.Web.Routes.IdentityExternalExchange;
	public const string ManageProvidersUrl = Prefix + Definitions.Web.Routes.IdentityManageProviders;
	public const string ManageMeUrl = Prefix + Definitions.Web.Routes.IdentityManageMe;
	public const string DefaultPassword = "TestPassword123!";

	public const string DefaultAdminUserName = "LeftofZen";
	public const string DefaultAdminPassword = "TestAdminPassword123!@#";

	static readonly Regex HiddenInputRegex = new("<input type=\\\"hidden\\\" name=\\\"([^\\\"]+)\\\" value=\\\"([^\\\"]+)\\\">", RegexOptions.Compiled);
	static readonly Regex FormActionRegex = new("<form[^>]*action=\\\"([^\\\"]+)\\\"", RegexOptions.Compiled);

	public static HttpClient CreateClient(ExternalAuthIntegrationFactory factory, string? bearerToken = null)
	{
		var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
		if (bearerToken is not null)
		{
			client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
		}

		return client;
	}

	public static async Task<string> LoginLocalAsync(HttpClient client, string email, string password)
	{
		using var login = await client.PostAsJsonAsync(Prefix + Definitions.Web.Routes.IdentityLogin + "?useCookies=false", new DtoLoginRequest(email, password));
		Assert.That(login.IsSuccessStatusCode, Is.True, await login.Content.ReadAsStringAsync());
		using var doc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
		var token = doc.RootElement.GetProperty("accessToken").GetString();
		Assert.That(token, Is.Not.Null.And.Not.Empty);
		return token!;
	}

	public static Task<string> LoginAdminAsync(HttpClient client) => LoginLocalAsync(client, DefaultAdminUserName, DefaultAdminPassword);

	// Drives the stub provider from the challenge endpoint to the API callback and returns the final
	// response (which is either the BFF handoff redirect or an error redirect).
	public static async Task<HttpResponseMessage> CompleteAuthorizeAsync(HttpClient client, string startUrl, string? approve = "test-user-1", bool deny = false)
	{
		var challenge = await client.GetAsync(startUrl);
		Assert.That(challenge.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await challenge.Content.ReadAsStringAsync());
		var authorizeUrl = challenge.Headers.Location!;
		if (!authorizeUrl.IsAbsoluteUri)
		{
			authorizeUrl = new Uri(client.BaseAddress!, authorizeUrl);
		}

		var authorizeResponse = await client.GetAsync(authorizeUrl);
		Assert.That(authorizeResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), await authorizeResponse.Content.ReadAsStringAsync());
		var html = await authorizeResponse.Content.ReadAsStringAsync();

		var actionMatch = FormActionRegex.Match(html);
		Assert.That(actionMatch.Success, Is.True, "expected a form action on the stub authorize page");
		var decisionUrl = new Uri(client.BaseAddress!, System.Net.WebUtility.HtmlDecode(actionMatch.Groups[1].Value));

		var fields = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (Match match in HiddenInputRegex.Matches(html))
		{
			fields[System.Net.WebUtility.HtmlDecode(match.Groups[1].Value)] = System.Net.WebUtility.HtmlDecode(match.Groups[2].Value);
		}

		if (deny)
		{
			fields["deny"] = "1";
		}
		else
		{
			fields["approve"] = approve!;
		}

		var decisionResponse = await client.PostAsync(decisionUrl, new FormUrlEncodedContent(fields));
		Assert.That(decisionResponse.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await decisionResponse.Content.ReadAsStringAsync());
		var callbackUrl = decisionResponse.Headers.Location!;
		if (!callbackUrl.IsAbsoluteUri)
		{
			callbackUrl = new Uri(client.BaseAddress!, callbackUrl);
		}

		return await client.GetAsync(callbackUrl);
	}

	public static string? GetQueryValue(Uri location, string key) =>
		QueryHelpers.ParseQuery(location.Query).TryGetValue(key, out var value) ? value.ToString() : null;

	public static async Task<(string AccessToken, DtoExternalExchangeResponse Response)> ExchangeAsync(HttpClient client, string code, string id = ExternalAuthIntegrationFactory.BffClientId, string secret = ExternalAuthIntegrationFactory.BffClientSecret)
	{
		var request = new HttpRequestMessage(HttpMethod.Post, ExchangeUrl)
		{
			Content = JsonContent.Create(new DtoExternalExchangeRequest(code)),
		};
		request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{id}:{secret}")));

		using var response = await client.SendAsync(request);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), await response.Content.ReadAsStringAsync());
		Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
		var payload = await response.Content.ReadFromJsonAsync<DtoExternalExchangeResponse>();
		Assert.That(payload, Is.Not.Null);
		Assert.That(payload!.Tokens.AccessToken, Is.Not.Null.And.Not.Empty);
		return (payload.Tokens.AccessToken, payload);
	}

	public static async Task<string> LoginWithStubAsync(HttpClient client, string approve = "test-user-1")
	{
		using var callback = await CompleteAuthorizeAsync(client, ChallengeUrl, approve);
		Assert.That(callback.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		var location = callback.Headers.Location!;
		Assert.That(location.GetLeftPart(UriPartial.Path), Is.EqualTo(ExternalAuthIntegrationFactory.BffCallbackUri));
		var code = GetQueryValue(location, "code");
		Assert.That(code, Is.Not.Null.And.Not.Empty);
		var (token, _) = await ExchangeAsync(client, code);
		return token;
	}

	public static async Task<string> RegisterAndLoginLocalAsync(HttpClient client, string userName, string? email = null)
	{
		email ??= $"{userName}@example.com";
		using var register = await client.PostAsJsonAsync(Prefix + Definitions.Web.Routes.IdentityRegister, new DtoRegisterRequest(email, userName, DefaultPassword));
		Assert.That(register.IsSuccessStatusCode, Is.True, await register.Content.ReadAsStringAsync());
		return await LoginLocalAsync(client, email, DefaultPassword);
	}

	public static void AssertStartupRejected(WebApplicationFactory<Program> factory, string expectedMessageFragment)
	{
		using (factory)
		{
			try
			{
				_ = factory.CreateClient();
				Assert.Fail("Expected application startup to fail validation.");
			}
			catch (Exception ex)
			{
				var messages = new List<string>();
				for (var current = (Exception?)ex; current is not null; current = current.InnerException)
				{
					messages.Add(current.Message);
				}

				Assert.That(string.Join(" | ", messages), Does.Contain(expectedMessageFragment));
			}
		}
	}
}
