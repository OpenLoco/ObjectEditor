using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class ServerSettingsRoutesTest
{
	const string SettingsUrl = "/v2/server/settings";
	const string StatusUrl = "/v2/server/status";

	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	[Test]
	public async Task Settings_RequireAdmin_ForAnonymousAndRegularUsers()
	{
		using var anon = CreateClient(_factory);
		using var user = CreateClient(_factory, await RegisterAndLoginLocalAsync(anon, "settingsuser"));

		foreach (var (method, url, body) in new (HttpMethod, string, HttpContent?)[]
		{
			(HttpMethod.Get, SettingsUrl, null),
			(HttpMethod.Put, SettingsUrl, JsonContent.Create(new DtoServerSettingsUpdate(true, true, "x"))),
		})
		{
			using var anonRequest = new HttpRequestMessage(method, url) { Content = body };
			using var anonResponse = await anon.SendAsync(anonRequest);
			Assert.That(anonResponse.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized), $"anonymous {method} {url}");

			using var userRequest = new HttpRequestMessage(method, url)
			{
				Content = body is null ? null : JsonContent.Create(new DtoServerSettingsUpdate(true, true, "x")),
			};
			using var userResponse = await user.SendAsync(userRequest);
			Assert.That(userResponse.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden), $"regular user {method} {url}");
		}
	}

	[Test]
	public async Task GetSettings_ReturnsConfiguredDefaultsAndNoOverrides()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		var settings = await admin.GetFromJsonAsync<DtoServerSettings>(SettingsUrl);

		Assert.That(settings, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(settings!.FrontendReadOnly, Is.False);
			Assert.That(settings.BackendReadOnly, Is.False);
			Assert.That(settings.FrontendReadOnlyDefault, Is.False);
			Assert.That(settings.BackendReadOnlyDefault, Is.False);
			Assert.That(settings.FrontendReadOnlyOverride, Is.Null);
			Assert.That(settings.BackendReadOnlyOverride, Is.Null);
			Assert.That(settings.MaintenanceMessage, Is.Null);
		}
	}

	[Test]
	public async Task UpdateSettings_PersistsOverridesAndReflectsInPublicStatus()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using var update = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(true, true, "  Scheduled maintenance  "));
		Assert.That(update.StatusCode, Is.EqualTo(HttpStatusCode.OK), await update.Content.ReadAsStringAsync());
		var updated = await update.Content.ReadFromJsonAsync<DtoServerSettings>();
		Assert.That(updated, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(updated!.FrontendReadOnly, Is.True);
			Assert.That(updated.BackendReadOnly, Is.True);
			Assert.That(updated.FrontendReadOnlyOverride, Is.True);
			Assert.That(updated.BackendReadOnlyOverride, Is.True);
			Assert.That(updated.MaintenanceMessage, Is.EqualTo("Scheduled maintenance"));
		}

		var refetched = await admin.GetFromJsonAsync<DtoServerSettings>(SettingsUrl);
		Assert.That(refetched, Is.EqualTo(updated));

		var status = await anon.GetFromJsonAsync<DtoServerStatus>(StatusUrl);
		Assert.That(status, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(status!.FrontendReadOnly, Is.True);
			Assert.That(status.BackendReadOnly, Is.True);
			Assert.That(status.MaintenanceMessage, Is.EqualTo("Scheduled maintenance"));
			Assert.That(status.IsReadOnly, Is.True);
		}

		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<Definitions.Database.LocoDbContext>();
		var stored = await db.ServerSettings.AsNoTracking().ToDictionaryAsync(x => x.Key, x => x.Value);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(stored["FrontendReadOnly"], Is.EqualTo("true"));
			Assert.That(stored["BackendReadOnly"], Is.EqualTo("true"));
			Assert.That(stored["MaintenanceMessage"], Is.EqualTo("Scheduled maintenance"));
		}
	}

	[Test]
	public async Task UpdateSettings_NullClearsOverridesAndRestoresConfiguredDefault()
	{
		using var readOnlyFactory = new BackendReadOnlyFactory();
		using var anon = CreateClient(readOnlyFactory);
		using var admin = CreateClient(readOnlyFactory, await LoginAdminAsync(anon));

		var initial = await admin.GetFromJsonAsync<DtoServerSettings>(SettingsUrl);
		Assert.That(initial, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(initial!.BackendReadOnly, Is.True);
			Assert.That(initial.BackendReadOnlyDefault, Is.True);
			Assert.That(initial.BackendReadOnlyOverride, Is.Null);
		}

		using var disable = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, false, null));
		Assert.That(disable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await disable.Content.ReadAsStringAsync());
		var disabled = await disable.Content.ReadFromJsonAsync<DtoServerSettings>();
		using (Assert.EnterMultipleScope())
		{
			Assert.That(disabled!.BackendReadOnly, Is.False);
			Assert.That(disabled.BackendReadOnlyOverride, Is.False);
			Assert.That(disabled.BackendReadOnlyDefault, Is.True);
		}

		using var clear = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, null, null));
		var cleared = await clear.Content.ReadFromJsonAsync<DtoServerSettings>();
		Assert.That(cleared, Is.Not.Null);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(cleared!.BackendReadOnly, Is.True, "clearing the override must fall back to the configured default");
			Assert.That(cleared.BackendReadOnlyOverride, Is.Null);
		}
	}

	[Test]
	public async Task MaintenanceMessage_ExplicitClearOverridesConfiguredFallback_AndNullRestoresIt()
	{
		using var configuredFactory = new ConfiguredMaintenanceFactory();
		using var anon = CreateClient(configuredFactory);
		using var admin = CreateClient(configuredFactory, await LoginAdminAsync(anon));

		var initial = await admin.GetFromJsonAsync<DtoServerSettings>(SettingsUrl);
		Assert.That(initial, Is.Not.Null);
		Assert.That(initial!.MaintenanceMessage, Is.EqualTo("Configured maintenance"));

		using (var clear = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, null, "   ")))
		{
			Assert.That(clear.StatusCode, Is.EqualTo(HttpStatusCode.OK), await clear.Content.ReadAsStringAsync());
			var cleared = await clear.Content.ReadFromJsonAsync<DtoServerSettings>();
			Assert.That(cleared!.MaintenanceMessage, Is.Null, "an explicitly cleared message must override the configured fallback");
		}

		using (var scope = configuredFactory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<Definitions.Database.LocoDbContext>();
			var stored = await db.ServerSettings.AsNoTracking().SingleAsync(x => x.Key == "MaintenanceMessage");
			Assert.That(stored.Value, Is.EqualTo(string.Empty));
		}

		var status = await anon.GetFromJsonAsync<DtoServerStatus>(StatusUrl);
		Assert.That(status!.MaintenanceMessage, Is.Null);

		using (var reset = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, null, null)))
		{
			Assert.That(reset.StatusCode, Is.EqualTo(HttpStatusCode.OK), await reset.Content.ReadAsStringAsync());
			var restored = await reset.Content.ReadFromJsonAsync<DtoServerSettings>();
			Assert.That(restored!.MaintenanceMessage, Is.EqualTo("Configured maintenance"), "null removes the override and restores the configured fallback");
		}
	}

	[Test]
	public async Task BackendReadOnly_BlocksGameDataWritesDynamically_WithoutRestart()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		// Turn read-only on at runtime.
		using var enable = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, true, null));
		Assert.That(enable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await enable.Content.ReadAsStringAsync());

		using (var blockedAuthor = await admin.PostAsJsonAsync("/v2/authors", new DtoAuthorEntry(0, "Blocked Author")))
		{
			Assert.That(blockedAuthor.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable), await blockedAuthor.Content.ReadAsStringAsync());
			var problem = await blockedAuthor.Content.ReadAsStringAsync();
			Assert.That(problem, Does.Contain("read-only").IgnoreCase);
		}

		// Admin maintenance routes keep working while read-only is on.
		using (var stillAllowed = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, false, null)))
		{
			Assert.That(stillAllowed.StatusCode, Is.EqualTo(HttpStatusCode.OK), await stillAllowed.Content.ReadAsStringAsync());
		}

		using var allowedAuthor = await admin.PostAsJsonAsync("/v2/authors", new DtoAuthorEntry(0, "Allowed Author"));
		Assert.That(allowedAuthor.StatusCode, Is.EqualTo(HttpStatusCode.Created), await allowedAuthor.Content.ReadAsStringAsync());
	}

	[Test]
	public async Task ConfiguredBackendReadOnly_BlocksWritesButAdminSettingsRolesAndAvailabilityRemainUsable()
	{
		using var readOnlyFactory = new BackendReadOnlyFactory();
		using var anon = CreateClient(readOnlyFactory);
		using var admin = CreateClient(readOnlyFactory, await LoginAdminAsync(anon));

		var status = await anon.GetFromJsonAsync<DtoServerStatus>(StatusUrl);
		Assert.That(status!.BackendReadOnly, Is.True);

		using (var blocked = await admin.PostAsJsonAsync("/v2/objects/missing", new DtoObjectMissingEntry(0, "BLOCKED", 123, Definitions.ObjectModels.Types.ObjectType.Vehicle)))
		{
			Assert.That(blocked.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable), await blocked.Content.ReadAsStringAsync());
		}

		using (var settings = await admin.GetAsync(SettingsUrl))
		{
			Assert.That(settings.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		}

		using (var role = await admin.PostAsJsonAsync("/v2/roles", new DtoRoleCreateRequest("ReadOnlyAdminRole")))
		{
			Assert.That(role.StatusCode, Is.EqualTo(HttpStatusCode.Created), await role.Content.ReadAsStringAsync());
		}

		Assert.That((await admin.GetAsync("/v2/objects/availability")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
	}

	[Test]
	public async Task FrontendReadOnly_DoesNotBlockAdminLoginOrSettingsChanges()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using var enable = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(true, null, null));
		Assert.That(enable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await enable.Content.ReadAsStringAsync());

		// A fresh admin login still succeeds and settings can be changed back.
		using var anon2 = CreateClient(_factory);
		using var admin2 = CreateClient(_factory, await LoginAdminAsync(anon2));
		using var disable = await admin2.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, null, null));
		Assert.That(disable.StatusCode, Is.EqualTo(HttpStatusCode.OK), await disable.Content.ReadAsStringAsync());
	}

	[Test]
	public async Task UpdateSettings_TooLongMaintenanceMessage_ReturnsBadRequest()
	{
		using var anon = CreateClient(_factory);
		using var admin = CreateClient(_factory, await LoginAdminAsync(anon));

		using var response = await admin.PutAsJsonAsync(SettingsUrl, new DtoServerSettingsUpdate(null, null, new string('x', 513)));

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
	}

	sealed class BackendReadOnlyFactory : ExternalAuthIntegrationFactory
	{
		protected override bool BackendReadOnly => true;
	}

	sealed class ConfiguredMaintenanceFactory : ExternalAuthIntegrationFactory
	{
		protected override IEnumerable<KeyValuePair<string, string?>> AdditionalConfiguration
		{
			get
			{
				foreach (var pair in base.AdditionalConfiguration)
				{
					yield return pair;
				}

				yield return new("ObjectService:MaintenanceMessage", "Configured maintenance");
			}
		}
	}
}
