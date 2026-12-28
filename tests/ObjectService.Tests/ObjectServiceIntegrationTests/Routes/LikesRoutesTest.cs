using Common;
using Definitions;
using Definitions.Database;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.ObjectModels.Types;
using Definitions.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using ObjectService;
using ObjectService.Tests.Integration;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using static Tests.ObjectServiceIntegrationTests.Routes.ExternalAuthTestHelpers;

namespace Tests.ObjectServiceIntegrationTests.Routes;

[TestFixture]
public class LikesRoutesTest
{
	ExternalAuthIntegrationFactory _factory = null!;

	[SetUp]
	public void SetUp() => _factory = new ExternalAuthIntegrationFactory();

	[TearDown]
	public void TearDown() => _factory.Dispose();

	async Task SeedObjectsAsync(params (ulong Id, string Name)[] objects)
	{
		using var scope = _factory.Services.CreateScope();
		var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
		foreach (var (id, name) in objects)
		{
			db.Objects.Add(new TblObject
			{
				Id = id,
				Name = name,
				ObjectType = ObjectType.Vehicle,
				ObjectSource = ObjectSource.Custom,
				Availability = ObjectAvailability.Available,
			});
		}

		await db.SaveChangesAsync();
	}

	[Test]
	public async Task Like_IsIdempotent_AndUnlikeIsIdempotent()
	{
		using var anon = CreateClient(_factory);
		await SeedObjectsAsync((1, "liked-object"));
		var token = await LoginWithStubAsync(anon, "test-user-1");
		using var client = CreateClient(_factory, token);

		using (var first = await client.PutAsync("/v2/objects/1/like", null))
		{
			Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var state = await first.Content.ReadFromJsonAsync<DtoObjectLikeState>();
			Assert.That(state, Is.EqualTo(new DtoObjectLikeState(1, true, 1)));
		}

		using (var second = await client.PutAsync("/v2/objects/1/like", null))
		{
			Assert.That(second.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var state = await second.Content.ReadFromJsonAsync<DtoObjectLikeState>();
			Assert.That(state, Is.EqualTo(new DtoObjectLikeState(1, true, 1)));
		}

		using (var detail = await client.GetAsync("/v2/objects/1"))
		{
			Assert.That(detail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var dto = await detail.Content.ReadFromJsonAsync<DtoObjectPostResponse>();
			Assert.That(dto!.LikeCount, Is.EqualTo(1));
			Assert.That(dto.LikedByMe, Is.True);
		}

		for (var i = 0; i < 2; i++)
		{
			using var unlike = await client.DeleteAsync("/v2/objects/1/like");
			Assert.That(unlike.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var state = await unlike.Content.ReadFromJsonAsync<DtoObjectLikeState>();
			Assert.That(state, Is.EqualTo(new DtoObjectLikeState(1, false, 0)));
		}
	}

	[Test]
	public async Task LikeCountsAndLikedByMe_AreCallerSpecific_AndAnonymousResponsesLeakNothing()
	{
		using var anon = CreateClient(_factory);
		await SeedObjectsAsync((1, "shared-object"));

		var token1 = await LoginWithStubAsync(anon, "test-user-1");
		var token2 = await LoginWithStubAsync(anon, "test-user-2");
		using var user1 = CreateClient(_factory, token1);
		using var user2 = CreateClient(_factory, token2);

		using (var like1 = await user1.PutAsync("/v2/objects/1/like", null))
		{
			Assert.That(like1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			Assert.That((await like1.Content.ReadFromJsonAsync<DtoObjectLikeState>())!.LikeCount, Is.EqualTo(1));
		}

		using (var like2 = await user2.PutAsync("/v2/objects/1/like", null))
		{
			Assert.That(like2.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			Assert.That((await like2.Content.ReadFromJsonAsync<DtoObjectLikeState>())!.LikeCount, Is.EqualTo(2));
		}

		// user1 still likes it, user2 un-likes it.
		using (var unlike = await user2.DeleteAsync("/v2/objects/1/like"))
		{
			Assert.That(unlike.StatusCode, Is.EqualTo(HttpStatusCode.OK));
			var state = await unlike.Content.ReadFromJsonAsync<DtoObjectLikeState>();
			Assert.That(state, Is.EqualTo(new DtoObjectLikeState(1, false, 1)));
		}

		// Authenticated list: likedByMe is present and caller-specific.
		var user1List = await user1.GetFromJsonAsync<DtoObjectEntry[]>("/v2/objects");
		Assert.That(user1List!.Single(o => o.Id == 1).LikedByMe, Is.True);
		Assert.That(user1List.Single(o => o.Id == 1).LikeCount, Is.EqualTo(1));

		var user2List = await user2.GetFromJsonAsync<DtoObjectEntry[]>("/v2/objects");
		Assert.That(user2List!.Single(o => o.Id == 1).LikedByMe, Is.False);
		Assert.That(user2List.Single(o => o.Id == 1).LikeCount, Is.EqualTo(1));

		// Anonymous list: likeCount is public, likedByMe is omitted entirely.
		using var anonListResponse = await anon.GetAsync("/v2/objects");
		Assert.That(anonListResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var anonJson = await anonListResponse.Content.ReadAsStringAsync();
		using var anonDoc = JsonDocument.Parse(anonJson);
		var element = anonDoc.RootElement.EnumerateArray().Single(e => e.GetProperty("id").GetInt64() == 1);
		Assert.That(element.GetProperty("likeCount").GetInt32(), Is.EqualTo(1));
		Assert.That(element.TryGetProperty("likedByMe", out _), Is.False, "anonymous list must not expose likedByMe");

		using var anonDetail = await anon.GetAsync("/v2/objects/1");
		Assert.That(anonDetail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var anonDetailDto = await anonDetail.Content.ReadFromJsonAsync<DtoObjectPostResponse>();
		Assert.That(anonDetailDto!.LikeCount, Is.EqualTo(1));
		Assert.That(anonDetailDto.LikedByMe, Is.Not.True);
	}

	[Test]
	public async Task MeLikes_ListsOwnLikesNewestFirst()
	{
		using var anon = CreateClient(_factory);
		await SeedObjectsAsync((1, "first-object"), (2, "second-object"), (3, "unliked-object"));
		var token = await LoginWithStubAsync(anon, "test-user-1");
		using var client = CreateClient(_factory, token);

		using (var r1 = await client.PutAsync("/v2/objects/1/like", null)) Assert.That(r1.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		using (var r2 = await client.PutAsync("/v2/objects/2/like", null)) Assert.That(r2.StatusCode, Is.EqualTo(HttpStatusCode.OK));

		// Pin deterministic timestamps so the ordering assertion does not depend on clock resolution.
		using (var scope = _factory.Services.CreateScope())
		{
			var db = scope.ServiceProvider.GetRequiredService<LocoDbContext>();
			foreach (var like in await db.UserObjectLikes.ToListAsync())
			{
				like.CreatedAtUtc = like.ObjectId == 1
					? new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
					: new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);
			}

			await db.SaveChangesAsync();
		}

		using var response = await client.GetAsync("/v2/me/likes");
		Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
		var likes = await response.Content.ReadFromJsonAsync<DtoObjectEntry[]>();
		Assert.That(likes!.Select(l => l.Id).ToArray(), Is.EqualTo(new ulong[] { 2, 1 }));
		Assert.That(likes.All(l => l.LikedByMe == true), Is.True);
		Assert.That(likes.All(l => l.LikeCount == 1), Is.True);
	}

	[Test]
	public async Task LikesEndpoints_RequireAuthentication()
	{
		using var anon = CreateClient(_factory);
		await SeedObjectsAsync((1, "some-object"));

		using var like = await anon.PutAsync("/v2/objects/1/like", null);
		Assert.That(like.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using var unlike = await anon.DeleteAsync("/v2/objects/1/like");
		Assert.That(unlike.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		using var mine = await anon.GetAsync("/v2/me/likes");
		Assert.That(mine.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
	}

	[Test]
	public async Task Like_UnknownObject_ReturnsNotFound()
	{
		using var anon = CreateClient(_factory);
		var token = await LoginWithStubAsync(anon, "test-user-1");
		using var client = CreateClient(_factory, token);

		using var like = await client.PutAsync("/v2/objects/999/like", null);
		Assert.That(like.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
		using var unlike = await client.DeleteAsync("/v2/objects/999/like");
		Assert.That(unlike.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
	}
}
