using System.Net;
using Definitions;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class ObjectServiceApiClientTests
{
	private static DtoObjectEntry CreateEntry(ulong id = 1)
		=> new(id, "INTERNAL", "Display", 123, "desc", ObjectSource.Custom, ObjectType.Vehicle, VehicleType.Train, ObjectAvailability.Available, null, null, new DateOnly(2024, 1, 1));

	[Test]
	public async Task IsHealthyAsync_ReturnsTrueForHealthyAndFalseForFailure()
	{
		var healthy = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.OK));
		Assert.That(await healthy.Api.IsHealthyAsync(), Is.True);
		Assert.That(healthy.Handler.Requests[0].RequestUri!.AbsolutePath, Is.EqualTo("/health"));

		var unhealthy = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
		Assert.That(await unhealthy.Api.IsHealthyAsync(), Is.False);

		var unreachable = new BffHarness(_ => throw new HttpRequestException("down"));
		Assert.That(await unreachable.Api.IsHealthyAsync(), Is.False);
	}

	[Test]
	public async Task ListObjectsAsync_SendsAnonymousGetToV2Objects()
	{
		var harness = new BffHarness(_ => RecordingHandler.Json(new List<DtoObjectEntry> { CreateEntry() }));

		var objects = await harness.Api.ListObjectsAsync();

		Assert.That(objects, Has.Count.EqualTo(1));
		Assert.That(objects[0].InternalName, Is.EqualTo("INTERNAL"));
		var request = harness.Handler.Requests.Single();
		Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
		Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/objects"));
		Assert.That(request.Headers.Authorization, Is.Null);
	}

	[Test]
	public async Task GetObjectAsync_ReturnsNullForNotFoundAndRequestsIncludeDatBytes()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.NotFound));

		var result = await harness.Api.GetObjectAsync(5);

		Assert.That(result, Is.Null);
		Assert.That(harness.Handler.Requests[0].RequestUri!.PathAndQuery, Is.EqualTo("/v2/objects/5?includeDatBytes=false"));
	}

	[Test]
	public async Task GetObjectAsync_ReturnsObjectOnSuccess()
	{
		const string json = "{\"id\":5,\"name\":\"RAW\",\"displayName\":\"Nice\",\"datChecksum\":null,\"description\":null,\"objectSource\":0,\"objectType\":24,\"vehicleType\":0,\"availability\":1,\"createdDate\":null,\"modifiedDate\":null,\"uploadedDate\":\"2024-01-01\",\"licence\":null,\"authors\":[],\"tags\":[],\"objectPacks\":[],\"datObjects\":[],\"stringTable\":{\"table\":{},\"objectId\":5},\"subObject\":null}";
		var harness = new BffHarness(_ => RecordingHandler.Problem(json, HttpStatusCode.OK));

		var result = await harness.Api.GetObjectAsync(5, includeDatBytes: true);

		Assert.That(result, Is.Not.Null);
		Assert.That(result!.Name, Is.EqualTo("RAW"));
		Assert.That(harness.Handler.Requests[0].RequestUri!.PathAndQuery, Is.EqualTo("/v2/objects/5?includeDatBytes=true"));
	}

	[Test]
	public void GetObjectAsync_ThrowsApiExceptionWithProblemDetails()
	{
		var harness = new BffHarness(_ => RecordingHandler.Problem(
			"{\"title\":\"Bad Request\",\"detail\":\"Bad id\",\"errors\":{\"id\":[\"Invalid\"]}}",
			HttpStatusCode.BadRequest));

		var exception = Assert.ThrowsAsync<ApiException>(async () => await harness.Api.GetObjectAsync(5));

		Assert.That(exception, Is.Not.Null);
		Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
		Assert.That(exception.Message, Is.EqualTo("Bad id"));
		Assert.That(exception.Errors["id"], Is.EqualTo(new[] { "Invalid" }));
	}

	[Test]
	public async Task DeleteObjectAsync_ReturnsFalseOnNotFoundAndTrueOnSuccess()
	{
		var missing = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
		var session = TestFactory.AddSession(missing.Store);
		missing.UseSession(session);
		Assert.That(await missing.Api.DeleteObjectAsync(1), Is.False);
		Assert.That(missing.Handler.Requests[0].Method, Is.EqualTo(HttpMethod.Delete));
		Assert.That(missing.Handler.Requests[0].Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));

		var ok = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.NoContent));
		ok.UseSession(TestFactory.AddSession(ok.Store));
		Assert.That(await ok.Api.DeleteObjectAsync(1), Is.True);
	}

	[Test]
	public void MutatingRequest_WithoutSessionThrowsUnauthorizedAndSendsNothing()
	{
		var harness = new BffHarness(_ => RecordingHandler.Json(new DtoObjectEntry[0]));

		var exception = Assert.ThrowsAsync<ApiException>(async () => await harness.Api.DeleteObjectAsync(1));

		Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		Assert.That(harness.Handler.Requests, Is.Empty);
	}

	[Test]
	public async Task GetRawAsync_ForwardsIfNoneMatchAndOptionalSession()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.NotModified));
		var session = TestFactory.AddSession(harness.Store);
		harness.UseSession(session);

		using var response = await harness.Api.GetRawAsync("/files/objects/1/file", "abc123");

		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotModified));
		var request = harness.Handler.Requests.Single();
		Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/files/objects/1/file"));
		Assert.That(request.Headers.IfNoneMatch.ToString(), Is.EqualTo("abc123"));
		Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
	}

	[Test]
	public async Task AuthenticatedRequest_RefreshesTokenOnceOn401AndRetriesWithNewToken()
	{
		var calls = new List<string>();
		BffHarness? harness = null;
		harness = new BffHarness(request =>
		{
			var path = request.RequestUri!.AbsolutePath;
			var auth = request.Headers.Authorization?.ToString();
			calls.Add($"{request.Method} {path} {auth}");

			if (path == "/v2/objects/mine")
			{
				return auth == "Bearer new-token"
					? RecordingHandler.Json(new List<DtoObjectEntry>())
					: new HttpResponseMessage(HttpStatusCode.Unauthorized);
			}

			if (path == "/v2/identity/refresh" && request.Method == HttpMethod.Post)
			{
				return RecordingHandler.Json(new TokenResponse("Bearer", "new-token", 3600, "refresh-2"));
			}

			if (path == "/v2/identity/manage/me")
			{
				return RecordingHandler.Json(TestFactory.User());
			}

			throw new InvalidOperationException($"Unexpected request {request.Method} {path}");
		});
		var session = TestFactory.AddSession(harness.Store, accessToken: "old-token", refreshToken: "refresh-1");
		harness.UseSession(session);

		var result = await harness.Api.ListMineObjectsAsync();

		Assert.That(result, Is.Empty);
		Assert.That(session.AccessToken, Is.EqualTo("new-token"));
		Assert.That(session.RefreshToken, Is.EqualTo("refresh-2"));
		Assert.That(harness.Handler.Bodies[1], Does.Contain("\"refreshToken\":\"refresh-1\""));
		Assert.That(calls, Is.EqualTo(new[]
		{
			"GET /v2/objects/mine Bearer old-token",
			"POST /v2/identity/refresh ",
			"GET /v2/identity/manage/me Bearer new-token",
			"GET /v2/objects/mine Bearer new-token",
		}));
	}

	[Test]
	public async Task AdminServerSettingsRequests_UseAdminRouteAndBearerToken()
	{
		var settings = new DtoServerSettings(true, false, "Maintenance", false, false, true, null);
		var harness = new BffHarness(request => request.RequestUri!.AbsolutePath == "/v2/server/settings"
			? RecordingHandler.Json(settings)
			: new HttpResponseMessage(HttpStatusCode.NotFound));
		harness.UseSession(TestFactory.AddSession(harness.Store));

		var read = await harness.Api.GetServerSettingsAsync();
		var updated = await harness.Api.UpdateServerSettingsAsync(new DtoServerSettingsUpdate(true, true, "Window"));

		Assert.That(read, Is.EqualTo(settings));
		Assert.That(updated, Is.EqualTo(settings));
		Assert.That(harness.Handler.Requests[0].Method, Is.EqualTo(HttpMethod.Get));
		Assert.That(harness.Handler.Requests[0].RequestUri!.AbsolutePath, Is.EqualTo("/v2/server/settings"));
		Assert.That(harness.Handler.Requests[0].Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
		Assert.That(harness.Handler.Requests[1].Method, Is.EqualTo(HttpMethod.Put));
		Assert.That(harness.Handler.Requests[1].RequestUri!.AbsolutePath, Is.EqualTo("/v2/server/settings"));
		Assert.That(harness.Handler.Requests[1].Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
		Assert.That(harness.Handler.Bodies[1], Does.Contain("\"frontendReadOnly\":true"));
		Assert.That(harness.Handler.Bodies[1], Does.Contain("\"backendReadOnly\":true"));
		Assert.That(harness.Handler.Bodies[1], Does.Contain("\"maintenanceMessage\":\"Window\""));
	}

	[Test]
	public async Task AdminAvailabilityRequests_UseAdminRoutesAndPayloads()
	{
		var item = new DtoObjectAvailability(1, "internal", "DISPLAY", ObjectType.Vehicle, ObjectSource.Custom, ObjectAvailability.Unavailable, ObjectAvailability.Available, false, true);
		var bulk = new DtoObjectAvailabilityBulkResult(1, [item]);
		var harness = new BffHarness(request =>
		{
			var path = request.RequestUri!.AbsolutePath;
			if (path == "/v2/objects/availability/bulk")
			{
				return RecordingHandler.Json(bulk);
			}

			if (path == "/v2/objects/availability/1")
			{
				return RecordingHandler.Json(item);
			}

			if (path == "/v2/objects/availability")
			{
				return RecordingHandler.Json(new List<DtoObjectAvailability> { item });
			}

			return new HttpResponseMessage(HttpStatusCode.NotFound);
		});
		harness.UseSession(TestFactory.AddSession(harness.Store));

		var list = await harness.Api.ListObjectAvailabilityAsync();
		var single = await harness.Api.GetObjectAvailabilityAsync(1);
		var set = await harness.Api.SetObjectAvailabilityAsync(1, false);
		var bulkResult = await harness.Api.BulkSetObjectAvailabilityAsync([1, 2], false);

		Assert.That(list, Has.Count.EqualTo(1));
		Assert.That(single, Is.EqualTo(item));
		Assert.That(set, Is.EqualTo(item));
		Assert.That(bulkResult.Updated, Is.EqualTo(1));
		Assert.That(harness.Handler.Requests[0].RequestUri!.AbsolutePath, Is.EqualTo("/v2/objects/availability"));
		Assert.That(harness.Handler.Requests[1].RequestUri!.AbsolutePath, Is.EqualTo("/v2/objects/availability/1"));
		Assert.That(harness.Handler.Requests[2].Method, Is.EqualTo(HttpMethod.Put));
		Assert.That(harness.Handler.Bodies[2], Does.Contain("\"availableOverride\":false"));
		Assert.That(harness.Handler.Requests[3].Method, Is.EqualTo(HttpMethod.Post));
		Assert.That(harness.Handler.Requests[3].RequestUri!.AbsolutePath, Is.EqualTo("/v2/objects/availability/bulk"));
		Assert.That(harness.Handler.Bodies[3], Does.Contain("\"objectIds\":[1,2]"));
		Assert.That(harness.Handler.Requests.All(r => r.Headers.Authorization?.ToString() == "Bearer access-token"), Is.True);
	}

	[Test]
	public async Task AdminRoleRequests_UseAdminRoutesAndPayloads()
	{
		var detail = new DtoRoleDetailDescriptor(2, "Moderator", false, ["tags:manage"], 1);
		var harness = new BffHarness(request =>
		{
			var path = request.RequestUri!.AbsolutePath;
			if (request.Method == HttpMethod.Delete && path == "/v2/roles/2")
			{
				return new HttpResponseMessage(HttpStatusCode.OK);
			}

			if (path == "/v2/roles/2/detail")
			{
				return RecordingHandler.Json(detail);
			}

			if (path is "/v2/roles" or "/v2/roles/2" or "/v2/roles/2/claims")
			{
				return RecordingHandler.Json(detail);
			}

			return new HttpResponseMessage(HttpStatusCode.NotFound);
		});
		harness.UseSession(TestFactory.AddSession(harness.Store));

		var fetched = await harness.Api.GetRoleDetailAsync(2);
		var created = await harness.Api.CreateRoleAsync("Moderator");
		var renamed = await harness.Api.RenameRoleAsync(2, "Mods");
		var toggled = await harness.Api.ToggleRoleClaimAsync(2, "tags:manage");
		var deleted = await harness.Api.DeleteRoleAsync(2);

		Assert.That(fetched, Is.Not.Null);
		Assert.That(fetched!.Id, Is.EqualTo(detail.Id));
		Assert.That(fetched.Name, Is.EqualTo(detail.Name));
		Assert.That(fetched.PermissionClaims, Is.EquivalentTo(detail.PermissionClaims));
		Assert.That(created.Name, Is.EqualTo(detail.Name));
		Assert.That(renamed!.Name, Is.EqualTo(detail.Name));
		Assert.That(toggled.Name, Is.EqualTo(detail.Name));
		Assert.That(deleted, Is.True);
		Assert.That(harness.Handler.Requests[0].RequestUri!.AbsolutePath, Is.EqualTo("/v2/roles/2/detail"));
		Assert.That(harness.Handler.Requests[1].Method, Is.EqualTo(HttpMethod.Post));
		Assert.That(harness.Handler.Requests[1].RequestUri!.AbsolutePath, Is.EqualTo("/v2/roles"));
		Assert.That(harness.Handler.Bodies[1], Does.Contain("\"name\":\"Moderator\""));
		Assert.That(harness.Handler.Requests[2].Method, Is.EqualTo(HttpMethod.Put));
		Assert.That(harness.Handler.Bodies[2], Does.Contain("\"name\":\"Mods\""));
		Assert.That(harness.Handler.Requests[3].RequestUri!.AbsolutePath, Is.EqualTo("/v2/roles/2/claims"));
		Assert.That(harness.Handler.Bodies[3], Does.Contain("\"claim\":\"tags:manage\""));
		Assert.That(harness.Handler.Requests[4].Method, Is.EqualTo(HttpMethod.Delete));
		Assert.That(harness.Handler.Requests.All(r => r.Headers.Authorization?.ToString() == "Bearer access-token"), Is.True);
	}
}