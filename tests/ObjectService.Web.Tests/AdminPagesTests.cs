using System.Net;
using System.Text.RegularExpressions;
using Common;
using Definitions;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.ObjectModels.Types;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class AdminPagesTests
{
	static BffEndpointsFactory CreateFactory(Func<HttpRequestMessage, HttpResponseMessage>? responder = null)
	{
		var factory = new BffEndpointsFactory();
		factory.Responder = responder ?? (_ => new HttpResponseMessage(HttpStatusCode.NotFound));
		return factory;
	}

	static HttpClient CreateClient(BffEndpointsFactory factory, string[]? roles = null)
	{
		var client = factory.CreateClient(new WebApplicationFactoryClientOptions
		{
			AllowAutoRedirect = false,
			BaseAddress = new Uri("https://localhost"),
		});

		if (roles is not null)
		{
			var store = factory.Services.GetRequiredService<BffSessionStore>();
			var session = store.Create(TestFactory.User(userName: "admin", roles: roles), new TokenResponse("Bearer", "admin-token", 3600, "refresh"));
			client.DefaultRequestHeaders.Add("Cookie", $"{BffAuthenticationDefaults.SessionCookieName}={session.Id}");
		}

		return client;
	}

	static async Task<string> GetHtmlAsync(HttpClient client, string url)
	{
		using var response = await client.GetAsync(url);
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), $"GET {url}");
		return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
	}

	[TestCase("/manage")]
	[TestCase("/manage/roles")]
	[TestCase("/manage/objects")]
	[TestCase("/manage/roles/1")]
	public async Task AdminPages_RedirectAnonymousToLogin(string url)
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory);

		using var response = await client.GetAsync(url);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location, Is.Not.Null);
		var location = new Uri(new Uri("https://localhost"), response.Headers.Location!);
		Assert.That(location.AbsoluteUri, Does.StartWith("https://localhost/account/login?returnUrl="));
	}

	[TestCase("/manage")]
	[TestCase("/manage/roles")]
	[TestCase("/manage/objects")]
	public async Task AdminPages_RedirectNonAdminToAccessDenied(string url)
	{
		using var factory = CreateFactory();
		using var client = CreateClient(factory, roles: []);

		using var response = await client.GetAsync(url);

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
		Assert.That(response.Headers.Location, Is.Not.Null);
		var location = new Uri(new Uri("https://localhost"), response.Headers.Location!);
		Assert.That(location.AbsoluteUri, Is.EqualTo("https://localhost/account/access-denied"));
	}

	[Test]
	public async Task AdminDashboard_RendersStatusSettingsAndQuickLinks()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/server/settings" => RecordingHandler.Json(new DtoServerSettings(true, false, "Maintenance tonight", false, false, true, null)),
			"/v2/users" => RecordingHandler.Json(new[] { new DtoUserListEntry(1, "admin", "admin@example.com", ["Admin"]) }),
			"/v2/roles" => RecordingHandler.Json(new[] { new DtoRoleEntry(1, "Admin") }),
			"/v2/objects/missing" => RecordingHandler.Json(Array.Empty<DtoObjectMissingEntry>()),
			"/v2/objects/availability" => RecordingHandler.Json(new[]
			{
				new DtoObjectAvailability(1, "internal", "DISPLAY", ObjectType.Vehicle, ObjectSource.Custom, ObjectAvailability.Available, ObjectAvailability.Available, null, true),
			}),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		using var client = CreateClient(factory, roles: ["Admin"]);

		var html = await GetHtmlAsync(client, "/manage");

		Assert.That(html, Does.Contain("Admin dashboard"));
		Assert.That(html, Does.Contain("Read-only mode and maintenance message"));
		Assert.That(html, Does.Contain("Save settings"));
		Assert.That(html, Does.Contain("Restore configuration defaults"));
		Assert.That(html, Does.Contain("Maintenance tonight"));
		Assert.That(html, Does.Contain("name=\"SettingsInput.FrontendReadOnly\""));
		Assert.That(html, Does.Contain("href=\"/manage/users\""));
		Assert.That(html, Does.Contain("href=\"/manage/roles\""));
		Assert.That(html, Does.Contain("href=\"/manage/objects\""));
		Assert.That(html, Does.Contain("href=\"/objects/missing\""));
		Assert.That(html, Does.Contain("Users and roles"));
		Assert.That(html, Does.Contain("Catalog availability"));
	}

	[Test]
	public async Task AdminRolesPages_RenderCreateListAndProtectedRoleDetails()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/roles" => RecordingHandler.Json(new[]
			{
				new DtoRoleEntry(1, "Admin"),
				new DtoRoleEntry(2, "Moderator"),
			}),
			"/v2/roles/1/detail" => RecordingHandler.Json(new DtoRoleDetailDescriptor(1, "Admin", true, [], 1)),
			"/v2/roles/2/detail" => RecordingHandler.Json(new DtoRoleDetailDescriptor(2, "Moderator", false, [Definitions.Identity.LocoPermissions.TagsManage], 2)),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		using var client = CreateClient(factory, roles: ["Admin"]);

		var indexHtml = await GetHtmlAsync(client, "/manage/roles");
		Assert.That(indexHtml, Does.Contain("Manage roles"));
		Assert.That(indexHtml, Does.Contain("Create a role"));
		Assert.That(indexHtml, Does.Contain("Moderator"));
		Assert.That(indexHtml, Does.Contain("Protected"));
		Assert.That(indexHtml, Does.Contain("name=\"CreateInput.Name\""));

		var adminHtml = await GetHtmlAsync(client, "/manage/roles/1");
		Assert.That(adminHtml, Does.Contain("Protected built-in role"));
		Assert.That(adminHtml, Does.Contain("cannot be renamed, deleted or have its claims changed"));

		var roleHtml = await GetHtmlAsync(client, "/manage/roles/2");
		Assert.That(roleHtml, Does.Contain("Rename role"));
		Assert.That(roleHtml, Does.Contain("Permission claims"));
		Assert.That(roleHtml, Does.Contain("Revoke tags:manage"));
		Assert.That(roleHtml, Does.Contain("assigned to 2 user(s)"));
	}

	[Test]
	public async Task AdminRolesIndex_RendersOneDeleteFormForMultipleUnusedRoles()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/roles" => RecordingHandler.Json(new[]
			{
				new DtoRoleEntry(1, "Admin"),
				new DtoRoleEntry(2, "UnusedA"),
				new DtoRoleEntry(3, "UnusedB"),
			}),
			"/v2/roles/1/detail" => RecordingHandler.Json(new DtoRoleDetailDescriptor(1, "Admin", true, [], 1)),
			"/v2/roles/2/detail" => RecordingHandler.Json(new DtoRoleDetailDescriptor(2, "UnusedA", false, [], 0)),
			"/v2/roles/3/detail" => RecordingHandler.Json(new DtoRoleDetailDescriptor(3, "UnusedB", false, [], 0)),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		using var client = CreateClient(factory, roles: ["Admin"]);

		var html = await GetHtmlAsync(client, "/manage/roles");

		var deleteFormCount = Regex.Matches(html, "name=\"_handler\"[^>]*value=\"role-delete\"").Count;
		Assert.That(deleteFormCount, Is.EqualTo(1), "static rendering requires a single form per handler name");
		Assert.That(Regex.IsMatch(html, "name=\"DeleteInput\\.Id\"[^>]*value=\"2\""), Is.True, "UnusedA delete button must submit its id");
		Assert.That(Regex.IsMatch(html, "name=\"DeleteInput\\.Id\"[^>]*value=\"3\""), Is.True, "UnusedB delete button must submit its id");
	}

	[Test]
	public async Task AdminObjectsPage_RendersAvailabilityAndBulkControlsWithFiltering()
	{
		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/objects/availability" => RecordingHandler.Json(new[]
			{
				new DtoObjectAvailability(1, "custom-available", "CUSTOM1", ObjectType.Vehicle, ObjectSource.Custom, ObjectAvailability.Available, ObjectAvailability.Available, null, true),
				new DtoObjectAvailability(2, "custom-hidden", "CUSTOM2", ObjectType.Bridge, ObjectSource.Custom, ObjectAvailability.Unavailable, ObjectAvailability.Available, false, true),
			}),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		using var client = CreateClient(factory, roles: ["Admin"]);

		var html = await GetHtmlAsync(client, "/manage/objects");
		Assert.That(html, Does.Contain("Catalog availability"));
		Assert.That(html, Does.Contain("custom-available"));
		Assert.That(html, Does.Contain("custom-hidden"));
		Assert.That(html, Does.Contain("Admin: Unavailable"));
		Assert.That(html, Does.Contain("Apply bulk action"));
		Assert.That(html, Does.Contain("name=\"BulkInput.ObjectIds\""));
		Assert.That(html, Does.Contain("name=\"BulkInput.Action\""));

		var filtered = await GetHtmlAsync(client, "/manage/objects?State=override-unavailable");
		Assert.That(filtered, Does.Contain("custom-hidden"));
		Assert.That(filtered, Does.Not.Contain("custom-available"));
	}

	[Test]
	public async Task ObjectDetailsPage_ShowsAdminAvailabilityPanelForAdmins()
	{
		var descriptor = new DtoObjectPostResponse(
			1,
			"internal-name",
			"CUSTOM1",
			123,
			"description",
			ObjectSource.Custom,
			ObjectType.Vehicle,
			null,
			ObjectAvailability.Available,
			null,
			null,
			DateOnly.UtcToday,
			null,
			[],
			[],
			[],
			[],
			new DtoStringTableDescriptor([], 1),
			null);
		var availability = new DtoObjectAvailability(1, "internal-name", "CUSTOM1", ObjectType.Vehicle, ObjectSource.Custom, ObjectAvailability.Available, ObjectAvailability.Available, null, true);

		using var factory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/objects/1" => RecordingHandler.Json(descriptor),
			"/v2/objects/availability/1" => RecordingHandler.Json(availability),
			"/v2/objects/1/images/metadata" => new HttpResponseMessage(HttpStatusCode.NotFound),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		using var client = CreateClient(factory, roles: ["Admin"]);

		var html = await GetHtmlAsync(client, "/objects/1");

		Assert.That(html, Does.Contain("Administrator availability"));
		Assert.That(html, Does.Contain("Mark available"));
		Assert.That(html, Does.Contain("Mark unavailable"));
		Assert.That(html, Does.Contain("Clear override (restore disk-derived)"));
		Assert.That(html, Does.Contain("None (disk-derived)"));
	}

	[Test]
	public async Task ExternalCallback_ReadOnlyMode_RejectsNonAdminAndAllowsAdmin()
	{
		using var nonAdminFactory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/exchange" => RecordingHandler.Json(new DtoExternalExchangeResponse(
				new DtoIdentityTokenResponse("Bearer", "api-token", 3600, "refresh"),
				TestFactory.User(userName: "discorduser"))),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		nonAdminFactory.ServerStatus = new DtoServerStatus(FrontendReadOnly: true, BackendReadOnly: false);
		using var nonAdminClient = CreateClient(nonAdminFactory);
		var nonAdminState = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow).Encode();
		using (var request = new HttpRequestMessage(HttpMethod.Get, "/bff/auth/callback?code=handoff"))
		{
			request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={nonAdminState}");
			using var response = await nonAdminClient.SendAsync(request);
			Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
			Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/login?error=readonly_admin_only"));
			Assert.That(nonAdminFactory.Services.GetRequiredService<BffSessionStore>().Count, Is.EqualTo(0));
		}

		using var adminFactory = CreateFactory(request => request.RequestUri!.AbsolutePath switch
		{
			"/v2/identity/external/exchange" => RecordingHandler.Json(new DtoExternalExchangeResponse(
				new DtoIdentityTokenResponse("Bearer", "api-token", 3600, "refresh"),
				TestFactory.User(userName: "admin", roles: ["Admin"]))),
			_ => new HttpResponseMessage(HttpStatusCode.NotFound),
		});
		adminFactory.ServerStatus = new DtoServerStatus(FrontendReadOnly: true, BackendReadOnly: false);
		using var adminClient = CreateClient(adminFactory);
		var adminState = BffOAuthState.Create("discord", "/account/manage", DateTimeOffset.UtcNow).Encode();
		using (var request = new HttpRequestMessage(HttpMethod.Get, "/bff/auth/callback?code=handoff"))
		{
			request.Headers.Add("Cookie", $"{BffOAuthState.CookieName}={adminState}");
			using var response = await adminClient.SendAsync(request);
			Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
			Assert.That(response.Headers.Location?.OriginalString, Is.EqualTo("/account/manage"));
			Assert.That(adminFactory.Services.GetRequiredService<BffSessionStore>().Count, Is.EqualTo(1));
		}
	}

	[Test]
	public async Task Layout_ShowsMaintenanceBannerAndAdminNavigationOnlyForAdmins()
	{
		using var factory = CreateFactory();
		factory.ServerStatus = new DtoServerStatus(FrontendReadOnly: false, BackendReadOnly: false, MaintenanceMessage: "Planned maintenance at 02:00 UTC");

		using var anon = CreateClient(factory);
		var anonHtml = await GetHtmlAsync(anon, "/status");
		Assert.That(anonHtml, Does.Contain("Planned maintenance at 02:00 UTC"));
		Assert.That(anonHtml, Does.Contain("maintenance-banner"));
		Assert.That(anonHtml, Does.Contain("href=\"/account/login?returnUrl=%2Fstatus\">Log in</a>"), "the login entry point must stay available so administrators can sign in");
		Assert.That(anonHtml, Does.Not.Contain("href=\"/manage/roles\""));

		using var admin = CreateClient(factory, roles: ["Admin"]);
		var adminHtml = await GetHtmlAsync(admin, "/status");
		Assert.That(adminHtml, Does.Contain("href=\"/manage\""));
		Assert.That(adminHtml, Does.Contain("href=\"/manage/users\""));
		Assert.That(adminHtml, Does.Contain("href=\"/manage/roles\""));
		Assert.That(adminHtml, Does.Contain("href=\"/manage/objects\""));
	}

	[Test]
	public async Task Layout_ReadOnlyMode_StillShowsLoginEntryPoint()
	{
		using var factory = CreateFactory();
		factory.ServerStatus = new DtoServerStatus(FrontendReadOnly: true, BackendReadOnly: false);

		using var client = CreateClient(factory);
		var html = await GetHtmlAsync(client, "/status");

		Assert.That(html, Does.Contain("Read-only"));
		Assert.That(html, Does.Contain("Log in"));
	}
}
