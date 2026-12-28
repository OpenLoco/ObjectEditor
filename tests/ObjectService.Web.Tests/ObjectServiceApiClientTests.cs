using System.Net;
using Definitions;
using Definitions.DTO;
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
}