using Dat.Data;
using Dat.FileParsing;
using Dat.Templates;
using Definitions;
using Definitions.DTO;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using WebRoutes = Definitions.Web.Routes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService.Tests.Integration;
using System.IO.Hashing;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

/// <summary>
/// Covers publishing edited DAT objects: uploads require an authenticated account, the server owns
/// the new object from the caller's identity, and binary-different edited content becomes a new
/// version (new object row) owned by that caller.
/// </summary>
[TestFixture]
public class ObjectUploadVersionTests
{
	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	static byte[] CreateDatBytes(string name, SawyerEncoding encoding)
	{
		var template = NewObjectTemplateFactory.Create(name, ObjectType.Cargo, ObjectSource.Custom, encoding);
		using var stream = SawyerStreamWriter.WriteLocoObject(
			name,
			ObjectType.Cargo,
			ObjectSource.Custom,
			encoding,
			NullLogger.Instance,
			template.LocoObject,
			allowWritingAsVanillaObjectSource: false);
		return stream.ToArray();
	}

	static HttpRequestMessage CreateUploadRequest(byte[] bytes)
		=> new(HttpMethod.Post, Prefix + WebRoutes.Objects)
		{
			Content = JsonContent.Create(new DtoObjectPost(
				Convert.ToBase64String(bytes),
				XxHash3.HashToUInt64(bytes),
				ObjectAvailability.Available,
				new DateOnly(2026, 1, 1),
				new DateOnly(2026, 1, 2))),
		};

	[Test]
	public void GeneratedDat_ParsesWithServerReader()
	{
		var bytes = CreateDatBytes("TSTOBJ00", SawyerEncoding.Uncompressed);
		var (datInfo, locoObject) = SawyerStreamReader.LoadFullObject(bytes, NullLogger.Instance);
		Assert.That(datInfo, Is.Not.Null);
		Assert.That(locoObject, Is.Not.Null);
	}

	[Test]
	public async Task AuthenticatedUpload_AssignsCallerAsOwner_AndEditedContentCreatesNewVersion()
	{
		using var client = CreateClient(_factory);
		var token = await LoginWithStubAsync(client, "test-user-1");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		var originalBytes = CreateDatBytes("TSTOBJ01", SawyerEncoding.Uncompressed);
		using var firstResponse = await client.SendAsync(CreateUploadRequest(originalBytes));
		Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created), await firstResponse.Content.ReadAsStringAsync());
		var original = await firstResponse.Content.ReadFromJsonAsync<DtoObjectPostResponse>();
		Assert.That(original, Is.Not.Null);

		// A binary-different edit (different encoding/content hash) is accepted as a new version/object.
		var editedBytes = CreateDatBytes("TSTOBJ01", SawyerEncoding.RunLengthSingle);
		Assert.That(XxHash3.HashToUInt64(originalBytes), Is.Not.EqualTo(XxHash3.HashToUInt64(editedBytes)), "edited DAT must have different content hash");
		using var secondResponse = await client.SendAsync(CreateUploadRequest(editedBytes));
		Assert.That(secondResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created), await secondResponse.Content.ReadAsStringAsync());
		var edited = await secondResponse.Content.ReadFromJsonAsync<DtoObjectPostResponse>();
		Assert.That(edited, Is.Not.Null);
		Assert.That(edited!.Id, Is.Not.EqualTo(original!.Id), "an edit creates a new cloud object version");

		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<Definitions.Database.LocoDbContext>();
		var user = await db.Users.SingleAsync(u => u.UserName == "Test_User_One");
		var originalRow = await db.Objects.SingleAsync(o => o.Id == original.Id);
		var editedRow = await db.Objects.SingleAsync(o => o.Id == edited.Id);
		using (Assert.EnterMultipleScope())
		{
			Assert.That(originalRow.OwnerUserId, Is.EqualTo(user.Id), "uploaded object is associated with the signed-in account");
			Assert.That(editedRow.OwnerUserId, Is.EqualTo(user.Id), "edited version is associated with the signed-in account");
			Assert.That(editedRow.Name, Is.Not.EqualTo(originalRow.Name), "server assigns a unique name when the previous version still exists");
		}

		// The caller's "my objects" list contains both the original and edited versions.
		using var mineResponse = await client.GetAsync($"{Prefix}{WebRoutes.Objects}{WebRoutes.Mine}");
		Assert.That(mineResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var mine = await mineResponse.Content.ReadFromJsonAsync<DtoObjectEntry[]>();
		Assert.That(mine!.Select(o => o.Id), Is.EquivalentTo(new[] { original.Id, edited.Id }));
	}

	[Test]
	public async Task AnonymousUpload_IsRejected()
	{
		using var client = CreateClient(_factory);
		var bytes = CreateDatBytes("TSTOBJ03", SawyerEncoding.Uncompressed);
		using var response = await client.SendAsync(CreateUploadRequest(bytes));
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}

	[Test]
	public async Task IdenticalUpload_ReturnsAcceptedWithoutCreatingAnotherVersion()
	{
		using var client = CreateClient(_factory);
		var token = await LoginWithStubAsync(client, "test-user-2");
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

		var bytes = CreateDatBytes("TSTOBJ04", SawyerEncoding.Uncompressed);
		using var first = await client.SendAsync(CreateUploadRequest(bytes));
		Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.Created), await first.Content.ReadAsStringAsync());

		using var duplicate = await client.SendAsync(CreateUploadRequest(bytes));
		Assert.That(duplicate.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
		Assert.That(await duplicate.Content.ReadAsStringAsync(), Does.Contain("already exists"));
	}
}
