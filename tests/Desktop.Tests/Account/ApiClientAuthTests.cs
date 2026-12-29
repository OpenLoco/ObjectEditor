using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService;
using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Tests.Account;

[TestFixture]
public class ApiClientAuthTests
{
	const string Server = "https://objects.example.test/";

	sealed class FakeSessionProvider : IApiSessionProvider
	{
		public string? AccessToken { get; set; } = "old-token";
		public string? RefreshedToken { get; set; } = "new-token";
		public int GetTokenCalls { get; private set; }
		public int RefreshCalls { get; private set; }
		public string? LastFailedToken { get; private set; }

		public Task<ApiSessionToken?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
		{
			GetTokenCalls++;
			return Task.FromResult(AccessToken is null ? null : new ApiSessionToken(AccessToken, DateTimeOffset.UtcNow.AddMinutes(5)));
		}

		public Task<ApiSessionToken?> RefreshAsync(string failedAccessToken, CancellationToken cancellationToken = default)
		{
			RefreshCalls++;
			LastFailedToken = failedAccessToken;
			AccessToken = RefreshedToken;
			return Task.FromResult(RefreshedToken is null ? null : new ApiSessionToken(RefreshedToken, DateTimeOffset.UtcNow.AddMinutes(5)));
		}
	}

	static ApiClient CreateClient(FakeSessionProvider? provider, SharedTestHttpMessageHandler handler)
		=> new(Server, NullLogger.Instance, "ObjectEditor", provider, () => handler);

	[Test]
	public async Task AuthenticatedRequest_AddsBearerToken()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/objects/mine"
				? SharedTestHttpMessageHandler.Json(Array.Empty<Definitions.DTO.DtoObjectEntry>())
				: SharedTestHttpMessageHandler.Empty(HttpStatusCode.NotFound));
		var provider = new FakeSessionProvider();
		var client = CreateClient(provider, handler);

		var objects = await client.ListMineObjectsAsync();

		Assert.That(objects, Is.Empty);
		var request = handler.Requests.Single();
		Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
		Assert.That(request.Uri!.AbsolutePath, Is.EqualTo("/v2/objects/mine"));
		Assert.That(request.Authorization, Is.EqualTo("Bearer old-token"));
	}

	[Test]
	public async Task GuestRequest_HasNoBearerAndPublicEndpointsRemainUsable()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/objects"
				? SharedTestHttpMessageHandler.Json(Array.Empty<Definitions.DTO.DtoObjectEntry>())
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "missing"));
		var client = CreateClient(null, handler);

		var objects = await client.GetObjectListAsync();

		Assert.That(objects, Is.Empty);
		Assert.That(handler.Requests.Single().Authorization, Is.Null);
	}

	[Test]
	public async Task UnauthorizedResponse_RefreshesOnceAndRetriesWithNewToken()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
		{
			if (request.RequestUri!.AbsolutePath != "/v2/objects/mine")
			{
				return SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected");
			}

			return request.Headers.Authorization?.ToString() == "Bearer new-token"
				? SharedTestHttpMessageHandler.Json(Array.Empty<Definitions.DTO.DtoObjectEntry>())
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.Unauthorized, "expired");
		});
		var provider = new FakeSessionProvider();
		var client = CreateClient(provider, handler);

		var objects = await client.ListMineObjectsAsync();

		Assert.That(objects, Is.Empty);
		Assert.That(provider.RefreshCalls, Is.EqualTo(1));
		Assert.That(provider.LastFailedToken, Is.EqualTo("old-token"));
		Assert.That(handler.Requests.Select(r => r.Authorization), Is.EqualTo(new[] { "Bearer old-token", "Bearer new-token" }));
	}

	[Test]
	public async Task UnauthorizedResponse_WhenRefreshFails_RetriesWithoutTokenAndReturnsUnauthorized()
	{
		var handler = new SharedTestHttpMessageHandler((_, _) => SharedTestHttpMessageHandler.Problem(HttpStatusCode.Unauthorized, "no session"));
		var provider = new FakeSessionProvider { RefreshedToken = null };
		var client = CreateClient(provider, handler);

		var exception = Assert.ThrowsAsync<ObjectServiceApiException>(async () => await client.ListMineObjectsAsync());

		Assert.That(exception!.IsUnauthorized, Is.True);
		Assert.That(provider.RefreshCalls, Is.EqualTo(1));
		Assert.That(handler.Requests.Count, Is.EqualTo(2));
		Assert.That(handler.Requests[1].Authorization, Is.Null);
	}

	[Test]
	public async Task ForbiddenResponse_ThrowsDetailedApiException()
	{
		var handler = new SharedTestHttpMessageHandler((_, _) =>
			SharedTestHttpMessageHandler.Problem(HttpStatusCode.Forbidden, "You do not own this object."));
		var provider = new FakeSessionProvider();
		var client = CreateClient(provider, handler);

		var exception = Assert.ThrowsAsync<ObjectServiceApiException>(async () => await client.DeleteObjectAsync(5));

		Assert.That(exception, Is.Not.Null);
		Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
		Assert.That(exception.IsForbidden, Is.True);
		Assert.That(exception.Message, Is.EqualTo("You do not own this object."));
		Assert.That(handler.Requests.Single().Method, Is.EqualTo(HttpMethod.Delete));
		Assert.That(handler.Requests.Single().Uri!.AbsolutePath, Is.EqualTo("/v2/objects/5"));
	}

	[Test]
	public async Task ExchangeNativeCode_PostsPkceVerifierWithoutClientSecretOrBearer()
	{
		var response = AccountTestData.ExchangeResponse(AccountTestData.User());
		var handler = new SharedTestHttpMessageHandler((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/identity/external/exchange"
				? SharedTestHttpMessageHandler.Json(response)
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected"));
		var provider = new FakeSessionProvider();
		var client = CreateClient(provider, handler);

		var result = await client.ExchangeExternalNativeCodeAsync("the-code", "the-verifier");

		Assert.That(result.User.UserName, Is.EqualTo("discord_user"));
		var request = handler.Requests.Single();
		Assert.That(request.Authorization, Is.Null);
		Assert.That(request.Body, Does.Contain("\"code\":\"the-code\""));
		Assert.That(request.Body, Does.Contain("\"codeVerifier\":\"the-verifier\""));
	}

	[Test]
	public async Task RefreshIdentityToken_UsesAnonymousClientAndReturnsTokens()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/identity/refresh"
				? SharedTestHttpMessageHandler.Json(new DtoAccessTokenResponse("Bearer", "fresh-token", 3600, "fresh-refresh"))
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected"));
		var provider = new FakeSessionProvider();
		var client = CreateClient(provider, handler);

		var refresh = await client.RefreshIdentityTokenAsync("old-refresh");

		Assert.That(refresh.AccessToken, Is.EqualTo("fresh-token"));
		Assert.That(refresh.RefreshToken, Is.EqualTo("fresh-refresh"));
		var request = handler.Requests.Single();
		Assert.That(request.Authorization, Is.Null);
		Assert.That(request.Body, Does.Contain("\"refreshToken\":\"old-refresh\""));
	}

	[Test]
	public async Task ExternalProviders_AreFetchedAnonymously()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/identity/external/providers"
				? SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider })
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected"));
		var provider = new FakeSessionProvider();
		var client = CreateClient(provider, handler);

		var providers = await client.GetExternalProvidersAsync();

		Assert.That(providers.Select(p => p.Provider), Is.EqualTo(new[] { "discord" }));
		Assert.That(handler.Requests.Single().Authorization, Is.Null);
	}

	[Test]
	public async Task SetServerAddress_UpdatesBaseAddressForFutureRequests()
	{
		var handler = new SharedTestHttpMessageHandler((_, _) => SharedTestHttpMessageHandler.Json(Array.Empty<DtoExternalProviderDescriptor>()));
		var client = CreateClient(null, handler);

		client.SetServerAddress("https://second.example.test/");
		_ = await client.GetExternalProvidersAsync();

		Assert.That(client.ServerAddress, Is.EqualTo("https://second.example.test/"));
		Assert.That(handler.Requests.Single().Uri!.Host, Is.EqualTo("second.example.test"));
	}
}
