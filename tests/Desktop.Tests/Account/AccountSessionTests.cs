using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Identity;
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
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Tests.Account;

[TestFixture]
public class AccountSessionTests
{
	const string Server = "https://objects.example.test/";
	readonly List<string> tempFiles = [];

	string TempFile()
	{
		var path = Path.Combine(Path.GetTempPath(), $"objecteditor-session-{Guid.NewGuid():N}.session");
		tempFiles.Add(path);
		return path;
	}

	[TearDown]
	public void TearDown()
	{
		foreach (var path in tempFiles)
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}

		tempFiles.Clear();
	}

	(ProtectedSessionStore Store, AccountSession Session, ApiClient Client) CreateSession(Func<HttpRequestMessage, string?, HttpResponseMessage> responder, IBrowserLauncher? browser = null, DtoCurrentUser? restoredUser = null, DateTimeOffset? restoredExpiry = null)
	{
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		if (restoredUser is not null)
		{
			_ = store.Save(new StoredAccountSession(
				Server,
				restoredUser,
				"Bearer",
				"old-token",
				"old-refresh",
				restoredExpiry ?? DateTimeOffset.UtcNow.AddMinutes(30)));
		}

		var session = new AccountSession(Server, NullLogger.Instance, store, browser);
		var handler = new SharedTestHttpMessageHandler(responder);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);
		session.Restore();
		return (store, session, client);
	}

	static string QueryValue(Uri uri, string key)
		=> FakeBrowserLauncher.ParseQuery(uri.Query).TryGetValue(key, out var value) ? value : string.Empty;

	static string ComputeChallenge(string verifier)
		=> Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

	[Test]
	public async Task LoginAsync_NativePkceFlow_OpensChallengeExchangesCodeAndStoresSession()
	{
		string? capturedVerifier = null;
		var handler = new SharedTestHttpMessageHandler((request, body) =>
		{
			return request.RequestUri!.AbsolutePath switch
			{
				"/v2/identity/external/providers" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider }),
				"/v2/identity/external/exchange" => CaptureExchange(body),
				"/v2/objects/mine" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.ObjectEntry(100) }),
				_ => SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri.AbsolutePath),
			};
		});
		var browser = new FakeBrowserLauncher { CallbackCode = "native-code-123" };
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		var session = new AccountSession(Server, NullLogger.Instance, store, browser);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);

		var result = await session.LoginAsync("discord");

		Assert.That(result, Is.True);
		Assert.That(session.IsSignedIn, Is.True);
		Assert.That(session.IsGuest, Is.False);
		Assert.That(session.CurrentUser!.UserName, Is.EqualTo("discord_user"));
		Assert.That(session.DisplayName, Is.EqualTo("discord_user"));
		Assert.That(session.AccountButtonText, Is.EqualTo("discord_user"));
		Assert.That(session.StatusText, Does.Contain("discord_user"));
		Assert.That(session.SessionExpiryText, Does.Contain("expires"));
		Assert.That(session.ErrorMessage, Is.Null);
		Assert.That(session.OwnedObjectIds, Does.Contain(100UL));

		Assert.That(browser.LastOpenedUri, Is.Not.Null);
		Assert.That(browser.LastOpenedUri!.Host, Is.EqualTo("objects.example.test"));
		Assert.That(browser.LastOpenedUri.AbsolutePath, Is.EqualTo("/v2/identity/external/discord/challenge"));
		var redirectUri = QueryValue(browser.LastOpenedUri, "redirect_uri");
		Assert.That(redirectUri, Does.StartWith("http://127.0.0.1:"));
		Assert.That(redirectUri, Does.EndWith("/callback"));
		Assert.That(QueryValue(browser.LastOpenedUri, "code_challenge_method"), Is.EqualTo("S256"));
		Assert.That(QueryValue(browser.LastOpenedUri, "state"), Is.Not.Empty);

		var exchangeRequestBody = handler.Requests.Single(r => r.Uri!.AbsolutePath == "/v2/identity/external/exchange").Body!;
		using (var document = JsonDocument.Parse(exchangeRequestBody))
		{
			capturedVerifier = document.RootElement.GetProperty("codeVerifier").GetString();
			Assert.That(document.RootElement.GetProperty("code").GetString(), Is.EqualTo("native-code-123"));
		}
		Assert.That(capturedVerifier, Is.Not.Null.And.Not.Empty);
		Assert.That(QueryValue(browser.LastOpenedUri, "code_challenge"), Is.EqualTo(ComputeChallenge(capturedVerifier!)));

		Assert.That(handler.Requests.Single(r => r.Uri!.AbsolutePath == "/v2/identity/external/exchange").Authorization, Is.Null);
		Assert.That(handler.Requests.Single(r => r.Uri!.AbsolutePath == "/v2/objects/mine").Authorization, Is.EqualTo("Bearer access-token"));

		Assert.That(File.Exists(path), Is.True);
		var stored = store.Load();
		Assert.That(stored, Is.Not.Null);
		Assert.That(stored!.AccessToken, Is.EqualTo("access-token"));
		Assert.That(stored.RefreshToken, Is.EqualTo("refresh-token"));
		Assert.That(stored.ServerAddress, Is.EqualTo(Server));

		await session.LogoutAsync();
		Assert.That(session.IsGuest, Is.True);
		Assert.That(session.AccountButtonText, Is.EqualTo("Guest"));
		Assert.That(session.ErrorMessage, Is.Null);
		Assert.That(File.Exists(path), Is.False);

		HttpResponseMessage CaptureExchange(string? body)
		{
			using var document = JsonDocument.Parse(body!);
			capturedVerifier = document.RootElement.GetProperty("codeVerifier").GetString();
			return SharedTestHttpMessageHandler.Json(AccountTestData.ExchangeResponse(AccountTestData.User(1, "discord_user")));
		}
	}

	[Test]
	public async Task LoginAsync_WhenProviderDeniesAccess_ShowsCancelledErrorAndStaysGuest()
	{
		var browser = new FakeBrowserLauncher { CallbackError = "access_denied" };
		var (_, session, _) = CreateSession((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/identity/external/providers"
				? SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider })
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected"), browser: browser);

		var result = await session.LoginAsync("discord");

		Assert.That(result, Is.False);
		Assert.That(session.IsGuest, Is.True);
		Assert.That(session.ErrorMessage, Is.EqualTo("Sign-in was cancelled."));
		Assert.That(session.HasError, Is.True);
	}

	[Test]
	public void Guest_HasNoPermissions()
	{
		var (_, session, _) = CreateSession((_, _) => SharedTestHttpMessageHandler.Empty());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(session.IsSignedIn, Is.False);
			Assert.That(session.IsGuest, Is.True);
			Assert.That(session.AccountButtonText, Is.EqualTo("Guest"));
			Assert.That(session.HasPermission(LocoPermissions.ObjectPacksModify), Is.False);
			Assert.That(session.CanCreateObjectPacks, Is.False);
			Assert.That(session.CanModifyObjectPacks, Is.False);
			Assert.That(session.CanCurate, Is.False);
			Assert.That(session.CanEditCloudObject(1, [], ObjectSource.Custom), Is.False);
		}
	}

	[Test]
	public void Admin_HasEveryPermissionAndCanEditAnyNonVanillaCloudObject()
	{
		var (_, session, _) = CreateSession((_, _) => SharedTestHttpMessageHandler.Empty(), restoredUser: AccountTestData.User(roles: ["Admin"]));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(session.IsAdmin, Is.True);
			Assert.That(session.CanCurate, Is.True);
			Assert.That(session.CanCreateObjectPacks, Is.True);
			Assert.That(session.CanModifyObjectPacks, Is.True);
			Assert.That(session.CanModifyScenarioPacks, Is.True);
			Assert.That(session.CanManageAuthors, Is.True);
			foreach (var permission in LocoPermissions.All)
			{
				Assert.That(session.HasPermission(permission), Is.True, permission);
			}

			Assert.That(session.CanEditCloudObject(999, [], ObjectSource.Custom), Is.True);
			Assert.That(session.CanEditCloudObject(999, [], ObjectSource.OpenLoco), Is.True);
			Assert.That(session.CanEditCloudObject(999, [], ObjectSource.LocomotionSteam), Is.False);
			Assert.That(session.CanEditCloudObject(999, [], ObjectSource.LocomotionGoG), Is.False);
		}
	}

	[Test]
	public void Curator_MatchesCuratorPolicy_ButNotPackModifyUnlessGranted()
	{
		var (_, session, _) = CreateSession((_, _) => SharedTestHttpMessageHandler.Empty(), restoredUser: AccountTestData.User(roles: ["Curator"], permissions: [LocoPermissions.TagsManage]));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(session.IsAdmin, Is.False);
			Assert.That(session.CanCurate, Is.True);
			Assert.That(session.CanCreateObjectPacks, Is.True);
			Assert.That(session.CanModifyObjectPacks, Is.False);
			Assert.That(session.CanModifyScenarioPacks, Is.False);
			Assert.That(session.CanEditCloudObject(5, [], ObjectSource.Custom), Is.True);
			Assert.That(session.CanEditCloudObject(5, [], ObjectSource.LocomotionSteam), Is.False);
		}
	}

	[Test]
	public void RegularUser_CanEditOwnedOrLinkedAuthorObjects_NotOthersOrVanilla()
	{
		var (_, session, _) = CreateSession((_, _) => SharedTestHttpMessageHandler.Empty(), restoredUser: AccountTestData.User(linkedAuthors: [new DtoLinkedAuthor(50, "Linked Author")]));
		session.SetOwnedObjectIds([100]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(session.IsAdmin, Is.False);
			Assert.That(session.CanCurate, Is.False);
			Assert.That(session.CanCreateObjectPacks, Is.True);
			Assert.That(session.CanModifyObjectPacks, Is.False);
			Assert.That(session.CanModifyScenarioPacks, Is.False);
			Assert.That(session.CanEditCloudObject(100, [], ObjectSource.Custom), Is.True, "owner");
			Assert.That(session.CanEditCloudObject(200, [new DtoAuthorEntry(50, "Linked Author")], ObjectSource.Custom), Is.True, "linked author");
			Assert.That(session.CanEditCloudObject(200, [new DtoAuthorEntry(51, "Other Author")], ObjectSource.Custom), Is.False, "unrelated object");
			Assert.That(session.CanEditCloudObject(100, [], ObjectSource.LocomotionSteam), Is.False, "vanilla locked even for owner");
		}
	}

	[Test]
	public async Task UnauthorizedResponse_RefreshesTokenOncePersistsNewTokensAndRetries()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
		{
			return request.RequestUri!.AbsolutePath switch
			{
				"/v2/objects/mine" => request.Headers.Authorization?.ToString() == "Bearer new-token"
					? SharedTestHttpMessageHandler.Json(Array.Empty<DtoObjectEntry>())
					: SharedTestHttpMessageHandler.Problem(HttpStatusCode.Unauthorized, "expired"),
				"/v2/identity/refresh" => SharedTestHttpMessageHandler.Json(new DtoAccessTokenResponse("Bearer", "new-token", 3600, "new-refresh")),
				_ => SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri.AbsolutePath),
			};
		});
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		_ = store.Save(new StoredAccountSession(Server, AccountTestData.User(), "Bearer", "old-token", "old-refresh", DateTimeOffset.UtcNow.AddMinutes(30)));
		var session = new AccountSession(Server, NullLogger.Instance, store);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);
		session.Restore();

		var objects = await client.ListMineObjectsAsync();

		Assert.That(objects, Is.Empty);
		Assert.That(session.IsSignedIn, Is.True);
		var stored = store.Load();
		Assert.That(stored, Is.Not.Null);
		Assert.That(stored!.AccessToken, Is.EqualTo("new-token"));
		Assert.That(stored.RefreshToken, Is.EqualTo("new-refresh"));
		Assert.That(handler.Requests.Count(r => r.Uri!.AbsolutePath == "/v2/identity/refresh"), Is.EqualTo(1));
		Assert.That(handler.Requests.Single(r => r.Uri!.AbsolutePath == "/v2/identity/refresh").Authorization, Is.Null);
		Assert.That(handler.Requests.Single(r => r.Uri!.AbsolutePath == "/v2/identity/refresh").Body, Does.Contain("\"refreshToken\":\"old-refresh\""));
		Assert.That(handler.Requests.Count(r => r.Uri!.AbsolutePath == "/v2/objects/mine"), Is.EqualTo(2));
	}

	[Test]
	public async Task ExpiredAccessToken_IsProactivelyRefreshedBeforeRequest()
	{
		var (_, session, client) = CreateSession(
			(request, _) => request.RequestUri!.AbsolutePath == "/v2/identity/refresh"
				? SharedTestHttpMessageHandler.Json(new DtoAccessTokenResponse("Bearer", "proactive-token", 3600, "refresh-2"))
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected"),
			restoredUser: AccountTestData.User(),
			restoredExpiry: DateTimeOffset.UtcNow.AddSeconds(-10));

		var token = await session.GetAccessTokenAsync();

		Assert.That(token, Is.Not.Null);
		Assert.That(token!.AccessToken, Is.EqualTo("proactive-token"));
	}

	[Test]
	public async Task RefreshFailure_MarksSessionExpiredAndClearsStoredSession()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
		{
			return request.RequestUri!.AbsolutePath switch
			{
				"/v2/objects/mine" => SharedTestHttpMessageHandler.Problem(HttpStatusCode.Unauthorized, "expired"),
				"/v2/identity/refresh" => SharedTestHttpMessageHandler.Problem(HttpStatusCode.Unauthorized, "refresh expired"),
				_ => SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, "unexpected"),
			};
		});
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		_ = store.Save(new StoredAccountSession(Server, AccountTestData.User(), "Bearer", "old-token", "old-refresh", DateTimeOffset.UtcNow.AddMinutes(30)));
		var session = new AccountSession(Server, NullLogger.Instance, store);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);
		session.Restore();

		var exception = Assert.ThrowsAsync<ObjectServiceApiException>(async () => await client.ListMineObjectsAsync());

		Assert.That(exception!.IsUnauthorized, Is.True);
		Assert.That(session.IsGuest, Is.True);
		Assert.That(session.IsSessionExpired, Is.True);
		Assert.That(session.HasError, Is.True);
		Assert.That(session.ErrorMessage, Does.Contain("expired"));
		Assert.That(session.AccountButtonText, Is.EqualTo("Sign in (expired)"));
		Assert.That(File.Exists(path), Is.False);
	}

	[Test]
	public async Task SwitchServer_ClearsIncompatibleSessionAndUpdatesApiClient()
	{
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		_ = store.Save(new StoredAccountSession(Server, AccountTestData.User(), "Bearer", "old-token", "old-refresh", DateTimeOffset.UtcNow.AddMinutes(30)));
		var handler = new SharedTestHttpMessageHandler((_, _) => SharedTestHttpMessageHandler.Empty());
		var session = new AccountSession(Server, NullLogger.Instance, store);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);
		session.Restore();

		await session.SwitchServerAsync("https://other.example.test/");

		Assert.That(session.IsGuest, Is.True);
		Assert.That(session.ServerAddress, Is.EqualTo("https://other.example.test/"));
		Assert.That(client.ServerAddress, Is.EqualTo("https://other.example.test/"));
		Assert.That(File.Exists(path), Is.False);
		Assert.That(store.Load(), Is.Null);
	}

	[Test]
	public void Restore_MismatchedServer_ClearsStoredSession()
	{
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		_ = store.Save(new StoredAccountSession("https://old.example.test/", AccountTestData.User(), "Bearer", "old-token", "old-refresh", DateTimeOffset.UtcNow.AddMinutes(30)));
		var session = new AccountSession("https://new.example.test/", NullLogger.Instance, store);

		session.Restore();

		Assert.That(session.IsGuest, Is.True);
		Assert.That(File.Exists(path), Is.False);
	}

	[Test]
	public void Restore_MatchingServer_RestoresSignedInSession()
	{
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		_ = store.Save(new StoredAccountSession(Server, AccountTestData.User(1, "restored_user"), "Bearer", "restored-token", "restored-refresh", DateTimeOffset.UtcNow.AddMinutes(30)));
		var session = new AccountSession(Server, NullLogger.Instance, store);

		session.Restore();

		Assert.That(session.IsSignedIn, Is.True);
		Assert.That(session.DisplayName, Is.EqualTo("restored_user"));
		Assert.That(File.Exists(path), Is.True);
	}
}
