using Definitions.DTO;
using Definitions.DTO.Identity;
using NUnit.Framework;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class PublicRouteAuthorizationTest
{
	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	static readonly string[] PublicGetRoutes =
	[
		"/v2/authors",
		"/v2/tags",
		"/v2/licences",
		"/v2/objects",
		"/v2/objects/missing",
		"/v2/scenarios",
		"/v2/scenariopacks",
		"/v2/music",
		"/v2/soundeffects",
		"/v2/tutorials",
		"/v2/graphics",
		"/v2/objectpacks",
		"/v2/server/status",
	];

	[TestCaseSource(nameof(PublicGetRoutes))]
	public async Task ReadOnlyEndpoints_AreAccessibleAnonymously(string route)
	{
		using var anon = CreateClient(_factory);
		using var response = await anon.GetAsync(route);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"{route}: {await response.Content.ReadAsStringAsync()}");
	}

	[Test]
	public async Task ProtectedEndpoints_RequireAuthentication_ForAnonymousCallers()
	{
		using var anon = CreateClient(_factory);

		var requests = new (HttpMethod Method, string Route, HttpContent? Body)[]
		{
			(HttpMethod.Get, "/v2/me/objectpacks", null),
			(HttpMethod.Get, "/v2/me/scenariopacks", null),
			(HttpMethod.Get, "/v2/me/likes", null),
			(HttpMethod.Get, "/v2/objects/mine", null),
			(HttpMethod.Get, "/v2/identity/manage/me", null),
			(HttpMethod.Get, "/v2/identity/manage/export", null),
			(HttpMethod.Get, "/v2/identity/manage/providers", null),
			(HttpMethod.Delete, "/v2/identity/manage/account", null),
			(HttpMethod.Put, "/v2/identity/manage/profile", JsonContent.Create(new DtoUserEntry(0, "x"))),
			(HttpMethod.Get, "/v2/users", null),
			(HttpMethod.Get, "/v2/roles", null),
			(HttpMethod.Get, "/v2/users/1/detail", null),
			(HttpMethod.Post, "/v2/users/1/authors/1", null),
			(HttpMethod.Delete, "/v2/users/1/authors/1", null),
			(HttpMethod.Post, "/v2/objects", JsonContent.Create(new object())),
			(HttpMethod.Put, "/v2/objects/1", JsonContent.Create(new object())),
			(HttpMethod.Delete, "/v2/objects/1", null),
			(HttpMethod.Put, "/v2/objects/1/like", null),
			(HttpMethod.Delete, "/v2/objects/1/like", null),
			(HttpMethod.Post, "/v2/objectpacks", JsonContent.Create(new object())),
			(HttpMethod.Post, "/v2/scenariopacks", JsonContent.Create(new object())),
			(HttpMethod.Post, "/v2/authors", JsonContent.Create(new object())),
			(HttpMethod.Post, "/v2/tags", JsonContent.Create(new object())),
			(HttpMethod.Post, "/v2/licences", JsonContent.Create(new object())),
			(HttpMethod.Post, LinkUrl, null),
			(HttpMethod.Post, ExchangeUrl, JsonContent.Create(new object())),
			(HttpMethod.Get, "/v2/server/settings", null),
			(HttpMethod.Put, "/v2/server/settings", JsonContent.Create(new DtoServerSettingsUpdate(true, true, null))),
			(HttpMethod.Get, "/v2/objects/availability", null),
			(HttpMethod.Get, "/v2/objects/availability/1", null),
			(HttpMethod.Put, "/v2/objects/availability/1", JsonContent.Create(new DtoObjectAvailabilityUpdate(true))),
			(HttpMethod.Post, "/v2/objects/availability/bulk", JsonContent.Create(new DtoObjectAvailabilityBulkUpdate([1], true))),
			(HttpMethod.Post, "/v2/roles", JsonContent.Create(new DtoRoleCreateRequest("x"))),
			(HttpMethod.Put, "/v2/roles/1", JsonContent.Create(new DtoRoleUpdateRequest("x"))),
			(HttpMethod.Delete, "/v2/roles/1", null),
			(HttpMethod.Get, "/v2/roles/1/detail", null),
			(HttpMethod.Post, "/v2/roles/1/claims", JsonContent.Create(new DtoRoleClaimRequest("tags:manage"))),
		};

		foreach (var (method, route, body) in requests)
		{
			using var request = new HttpRequestMessage(method, route) { Content = body };
			using var response = await anon.SendAsync(request);
			Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), $"{method} {route} returned {(int)response.StatusCode}");
		}
	}

	[Test]
	public async Task OpenApi_DescribesProductionSurface_AndExcludesTestProviderEndpoints()
	{
		using var anon = CreateClient(_factory);
		using var response = await anon.GetAsync("/openapi/v1.json");
		var body = await response.Content.ReadAsStringAsync();
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

		using var doc = JsonDocument.Parse(body);
		var paths = doc.RootElement.GetProperty("paths");
		var pathKeys = paths.EnumerateObject().Select(p => p.Name).ToArray();

		// The test/stub provider surface must never be advertised as an API.
		Assert.That(pathKeys.Where(p => p.Contains("/identity/external/test", StringComparison.OrdinalIgnoreCase)), Is.Empty);
		foreach (var forbidden in new[] { "/authorize", "/authorize/decision", "/token", "/userinfo", "/identity/external/test/callback", "/identity/dev-login" })
		{
			Assert.That(pathKeys.Where(p => p.Contains(forbidden, StringComparison.OrdinalIgnoreCase)), Is.Empty, $"openapi leaked {forbidden}");
		}

		// Real production routes are documented.
		Assert.That(pathKeys, Does.Contain("/v2/identity/external/exchange"));
		Assert.That(pathKeys, Does.Contain("/v2/identity/manage/export"));
		Assert.That(pathKeys, Does.Contain("/v2/objects/{id}/like"));
		Assert.That(pathKeys, Does.Contain("/v2/me/likes"));
		Assert.That(pathKeys, Does.Contain("/v2/server/settings"));
		Assert.That(pathKeys, Does.Contain("/v2/objects/availability"));
		Assert.That(pathKeys, Does.Contain("/v2/objects/availability/{id}"));
		Assert.That(pathKeys, Does.Contain("/v2/roles/{id}/detail"));

		// The document declares bearer authentication.
		Assert.That(doc.RootElement.GetProperty("components").TryGetProperty("securitySchemes", out var schemes), Is.True);
		Assert.That(schemes.EnumerateObject().Any(s => s.Name.Contains("Bearer", StringComparison.OrdinalIgnoreCase)), Is.True);
	}
}
