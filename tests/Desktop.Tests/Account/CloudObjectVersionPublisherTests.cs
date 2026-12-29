using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using Gui.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Tests.Account;

[TestFixture]
public class CloudObjectVersionPublisherTests
{
	const string Server = "https://objects.example.test/";

	sealed record Harness(CloudObjectVersionPublisher Publisher, AccountSession Session, SharedTestHttpMessageHandler Handler, string SessionPath);

	Harness CreateHarness(Func<HttpRequestMessage, string?, HttpResponseMessage> responder, bool signedIn = true)
	{
		var sessionPath = Path.Combine(Path.GetTempPath(), $"objecteditor-session-{Guid.NewGuid():N}.session");
		var store = new ProtectedSessionStore(sessionPath, new PassthroughSecretProtector());
		if (signedIn)
		{
			_ = store.Save(new StoredAccountSession(
				Server,
				AccountTestData.User(7, "editor_user", linkedAuthors: [new Definitions.DTO.Identity.DtoLinkedAuthor(50, "Linked Author")]),
				"Bearer",
				"access-token",
				"refresh-token",
				DateTimeOffset.UtcNow.AddMinutes(30)));
		}

		var session = new AccountSession(Server, NullLogger.Instance, store);
		var handler = new SharedTestHttpMessageHandler(responder);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);
		session.Restore();
		return new Harness(new CloudObjectVersionPublisher(client, session, NullLogger.Instance), session, handler, sessionPath);
	}

	[TearDown]
	public void TearDown()
	{
		foreach (var path in Directory.GetFiles(Path.GetTempPath(), "objecteditor-session-*.session"))
		{
			try
			{
				File.Delete(path);
			}
			catch (IOException)
			{
			}
		}
	}

	static DtoObjectPostResponse UploadedDescriptor(ulong id = 500, string name = "NEWVERS", uint checksum = 2222, ulong xxHash = 9999)
		=> new(
			id,
			name,
			"NEWVERS",
			checksum,
			null,
			ObjectSource.Custom,
			ObjectType.Vehicle,
			VehicleType.Train,
			ObjectAvailability.Available,
			new DateOnly(2026, 1, 1),
			new DateOnly(2026, 1, 2),
			new DateOnly(2026, 1, 3),
			null,
			[],
			[],
			[],
			[new DtoDatObjectEntry(900, "NEWVERS", checksum, xxHash, id)],
			new DtoStringTableDescriptor(new Dictionary<string, Dictionary<LanguageId, string>>(), id),
			null);

	static DtoObjectPostResponse MetadataTemplate(ulong sourceId = 100)
		=> new(
			sourceId,
			"OLDNAME",
			"Old Display",
			1111,
			"old description",
			ObjectSource.Custom,
			ObjectType.Vehicle,
			VehicleType.Train,
			ObjectAvailability.Available,
			new DateOnly(2025, 1, 1),
			new DateOnly(2025, 1, 2),
			new DateOnly(2025, 1, 3),
			null,
			[new DtoAuthorEntry(50, "Linked Author")],
			[new DtoTagEntry(60, "tag-one")],
			[new DtoItemPackEntry(70, "pack-one", null, null, null, default, null)],
			[new DtoDatObjectEntry(800, "OLDNAME", 1111, 1234, sourceId)],
			new DtoStringTableDescriptor(new Dictionary<string, Dictionary<LanguageId, string>>
			{
				["Name"] = new() { [LanguageId.English_UK] = "Old Display" },
			}, sourceId),
			null);

	static CloudVersionRequest CreateRequest(DtoObjectPostResponse? template = null, ulong? sourceHash = 1234, ulong newHash = 5678)
	{
		// Use a small deterministic byte payload; the publisher computes the hash itself. Tests that
		// need a specific hash only need it to differ from sourceHash (for 202 handling).
		var datBytes = BitConverter.GetBytes(newHash);
		var metadataTemplate = template ?? MetadataTemplate();
		return new CloudVersionRequest(
			100,
			datBytes,
			new DateOnly(2025, 1, 1),
			new DateOnly(2025, 1, 2),
			ObjectAvailability.Available,
			sourceHash,
			(targetId, uploaded) =>
			{
				var uploadedDatObjects = uploaded?.DatObjects is { Count: > 0 } dats ? dats : metadataTemplate.DatObjects;
				return metadataTemplate with
				{
					Id = targetId,
					Name = uploaded?.Name ?? metadataTemplate.Name,
					DatChecksum = uploaded?.DatChecksum ?? metadataTemplate.DatChecksum,
					ObjectSource = uploaded?.ObjectSource ?? metadataTemplate.ObjectSource,
					ObjectType = uploaded?.ObjectType ?? metadataTemplate.ObjectType,
					VehicleType = uploaded?.VehicleType ?? metadataTemplate.VehicleType,
					UploadedDate = uploaded?.UploadedDate ?? metadataTemplate.UploadedDate,
					DatObjects = uploadedDatObjects,
					StringTable = new DtoStringTableDescriptor(metadataTemplate.StringTable.Table, targetId),
				};
			});
	}

	[Test]
	public void MarkObjectOwned_AllowsRegularUserToEditNewlyUploadedVersion()
	{
		var harness = CreateHarness((_, _) => SharedTestHttpMessageHandler.Empty(), signedIn: true);
		Assert.That(harness.Session.CanEditCloudObject(500, [], ObjectSource.Custom), Is.False);

		harness.Session.MarkObjectOwned(500);

		Assert.That(harness.Session.CanEditCloudObject(500, [], ObjectSource.Custom), Is.True);
		Assert.That(harness.Session.OwnedObjectIds, Does.Contain(500UL));
	}

	[Test]
	public async Task Guest_DoesNotUploadAndStaysLocalOnly()
	{
		var harness = CreateHarness((_, _) => SharedTestHttpMessageHandler.Empty(), signedIn: false);

		var result = await harness.Publisher.PublishAsync(CreateRequest(), canEditSource: true);

		Assert.That(result.Outcome, Is.EqualTo(CloudVersionOutcome.NotSignedIn));
		Assert.That(harness.Handler.Requests, Is.Empty);
	}

	[Test]
	public async Task SignedInWithoutEditPermission_DoesNotUpload()
	{
		var harness = CreateHarness((_, _) => SharedTestHttpMessageHandler.Empty(), signedIn: true);

		var result = await harness.Publisher.PublishAsync(CreateRequest(), canEditSource: false);

		Assert.That(result.Outcome, Is.EqualTo(CloudVersionOutcome.NotPermitted));
		Assert.That(harness.Handler.Requests, Is.Empty);
	}

	[Test]
	public async Task SignedInEditor_UploadsDatVersionThenCopiesMetadataAndReturnsNewIdentity()
	{
		var uploaded = UploadedDescriptor(500, "NEWVERS", 2222, 9999);
		var updated = uploaded with { Description = "old description" };
		var harness = CreateHarness((request, _) =>
		{
			if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/v2/objects") return SharedTestHttpMessageHandler.Json(uploaded, HttpStatusCode.Created);
			if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath == "/v2/objects/500") return SharedTestHttpMessageHandler.Json(updated);
			return SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri!.AbsolutePath);
		});

		var result = await harness.Publisher.PublishAsync(CreateRequest(), canEditSource: true);

		Assert.That(result.Outcome, Is.EqualTo(CloudVersionOutcome.NewVersionUploaded));
		Assert.That(result.TargetObjectId, Is.EqualTo(500UL));
		Assert.That(result.Descriptor?.Id, Is.EqualTo(500UL));
		Assert.That(result.MetadataSynced, Is.True);
		Assert.That(harness.Handler.Requests.Select(r => $"{r.Method} {r.Uri!.AbsolutePath} {r.Authorization}"), Is.EqualTo(new[]
		{
			"POST /v2/objects Bearer access-token",
			"PUT /v2/objects/500 Bearer access-token",
		}));

		var uploadBody = harness.Handler.Requests[0].Body!;
		using (var document = JsonDocument.Parse(uploadBody))
		{
			Assert.That(document.RootElement.GetProperty("datBytesAsBase64").GetString(), Is.Not.Null.And.Not.Empty);
			Assert.That(document.RootElement.GetProperty("initialAvailability").GetInt32(), Is.EqualTo((int)ObjectAvailability.Available));
		}

		var metadataBody = harness.Handler.Requests[1].Body!;
		using (var document = JsonDocument.Parse(metadataBody))
		{
			var root = document.RootElement;
			Assert.That(root.GetProperty("id").GetUInt64(), Is.EqualTo(500UL));
			// Server-assigned unique identity fields must win over the stale source object values.
			Assert.That(root.GetProperty("name").GetString(), Is.EqualTo("NEWVERS"));
			Assert.That(root.GetProperty("datChecksum").GetUInt32(), Is.EqualTo(2222u));
			// Metadata from the edited object is copied to the new version, including its authors.
			Assert.That(root.GetProperty("description").GetString(), Is.EqualTo("old description"));
			Assert.That(root.GetProperty("authors").EnumerateArray().Single().GetProperty("name").GetString(), Is.EqualTo("Linked Author"));
			Assert.That(root.GetProperty("tags").EnumerateArray().Single().GetProperty("name").GetString(), Is.EqualTo("tag-one"));
			Assert.That(root.GetProperty("stringTable").GetProperty("objectId").GetUInt64(), Is.EqualTo(500UL));
			Assert.That(root.GetProperty("stringTable").GetProperty("table").GetProperty("Name").EnumerateObject().Single().Value.GetString(), Is.EqualTo("Old Display"));
		}
	}

	[Test]
	public async Task UnchangedDatContent_OnlySyncsMetadataOnExistingCloudObject()
	{
		var sourceHash = System.IO.Hashing.XxHash3.HashToUInt64(BitConverter.GetBytes(5678UL));
		var updated = MetadataTemplate(100) with { Description = "metadata changed" };
		var harness = CreateHarness((request, _) =>
		{
			if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/v2/objects") return SharedTestHttpMessageHandler.Problem(HttpStatusCode.Accepted, "Object with identical content already exists.");
			if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath == "/v2/objects/100") return SharedTestHttpMessageHandler.Json(updated);
			return SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri!.AbsolutePath);
		});

		var result = await harness.Publisher.PublishAsync(CreateRequest(sourceHash: sourceHash), canEditSource: true);

		Assert.That(result.Outcome, Is.EqualTo(CloudVersionOutcome.MetadataOnlyUpdated));
		Assert.That(result.TargetObjectId, Is.EqualTo(100UL));
		Assert.That(result.MetadataSynced, Is.True);
		Assert.That(harness.Handler.Requests.Select(r => $"{r.Method} {r.Uri!.AbsolutePath}"), Is.EqualTo(new[]
		{
			"POST /v2/objects",
			"PUT /v2/objects/100",
		}));
	}

	[Test]
	public async Task ContentMatchingAnotherObject_DoesNotUpdateMetadataOrAdoptIt()
	{
		var harness = CreateHarness((request, _) =>
			request.Method == HttpMethod.Post
				? SharedTestHttpMessageHandler.Problem(HttpStatusCode.Accepted, "Object with identical content already exists.")
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri!.AbsolutePath));

		// Source hash deliberately differs from the edited bytes hash: the duplicate is a different object.
		var result = await harness.Publisher.PublishAsync(CreateRequest(sourceHash: 1111), canEditSource: true);

		Assert.That(result.Outcome, Is.EqualTo(CloudVersionOutcome.ContentAlreadyExists));
		Assert.That(result.TargetObjectId, Is.EqualTo(100UL));
		Assert.That(result.Descriptor, Is.Null);
		Assert.That(harness.Handler.Requests.Count, Is.EqualTo(1));
		Assert.That(harness.Handler.Requests.Single().Method, Is.EqualTo(HttpMethod.Post));
	}

	[Test]
	public async Task UploadAcceptedButMetadataSyncFails_StillReturnsUploadedDescriptorForAdoption()
	{
		var uploaded = UploadedDescriptor(500, "NEWVERS", 2222, 9999);
		var harness = CreateHarness((request, _) =>
		{
			if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/v2/objects") return SharedTestHttpMessageHandler.Json(uploaded, HttpStatusCode.Created);
			if (request.Method == HttpMethod.Put && request.RequestUri!.AbsolutePath == "/v2/objects/500") return SharedTestHttpMessageHandler.Problem(HttpStatusCode.Forbidden, "no permission");
			return SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri!.AbsolutePath);
		});

		var result = await harness.Publisher.PublishAsync(CreateRequest(), canEditSource: true);

		Assert.That(result.Outcome, Is.EqualTo(CloudVersionOutcome.NewVersionUploaded));
		Assert.That(result.TargetObjectId, Is.EqualTo(500UL));
		Assert.That(result.Descriptor?.Id, Is.EqualTo(500UL));
		Assert.That(result.MetadataSynced, Is.False);
		Assert.That(result.MetadataError, Does.Contain("no permission"));
	}

	[Test]
	public async Task UnauthorizedUpload_PropagatesForCallerSessionHandling()
	{
		var harness = CreateHarness((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/identity/refresh"
				? SharedTestHttpMessageHandler.Json(new Definitions.DTO.Identity.DtoAccessTokenResponse("Bearer", "refreshed-token", 3600, "refresh-2"))
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.Unauthorized, "expired"));
		var exception = Assert.ThrowsAsync<ObjectServiceApiException>(async () =>
			await harness.Publisher.PublishAsync(CreateRequest(), canEditSource: true));
		Assert.That(exception!.IsUnauthorized, Is.True);
		Assert.That(harness.Handler.Requests.Any(r => r.Uri!.AbsolutePath == "/v2/identity/refresh"), Is.True);
	}
}
