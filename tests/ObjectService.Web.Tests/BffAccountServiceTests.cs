using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Definitions.DTO.Identity;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class BffAccountServiceTests
{
	private static BffHarness CreateLoginHarness(DtoCurrentUser? user = null, bool failLogin = false)
	{
		var harness = new BffHarness(request =>
		{
			var path = request.RequestUri!.AbsolutePath;
			if (path == "/v2/identity/login")
			{
				return failLogin
					? RecordingHandler.Problem("{\"title\":\"Unauthorized\",\"detail\":\"Invalid credentials\"}", HttpStatusCode.Unauthorized)
					: RecordingHandler.Json(new TokenResponse("Bearer", "api-token", 3600, "api-refresh"));
			}

			if (path == "/v2/identity/manage/me")
			{
				Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer api-token"));
				return RecordingHandler.Json(user ?? TestFactory.User());
			}

			throw new InvalidOperationException($"Unexpected request {request.Method} {request.RequestUri}");
		});
		harness.HttpContextAccessor.HttpContext = TestFactory.CreateContext();
		return harness;
	}

	[Test]
	public async Task LoginAsync_CreatesServerSessionAndHttpOnlyCookieWithoutExposingTokens()
	{
		var harness = CreateLoginHarness();

		var session = await harness.Accounts.LoginAsync("user@example.com", "secret");

		Assert.That(session.AccessToken, Is.EqualTo("api-token"));
		Assert.That(session.RefreshToken, Is.EqualTo("api-refresh"));
		Assert.That(harness.Store.Count, Is.EqualTo(1));

		var loginRequest = harness.Handler.Requests[0];
		Assert.That(loginRequest.Method, Is.EqualTo(HttpMethod.Post));
		Assert.That(loginRequest.RequestUri!.PathAndQuery, Is.EqualTo("/v2/identity/login?useCookies=false"));
		using var body = JsonDocument.Parse(harness.Handler.Bodies[0]!);
		Assert.That(body.RootElement.GetProperty("email").GetString(), Is.EqualTo("user@example.com"));
		Assert.That(body.RootElement.GetProperty("password").GetString(), Is.EqualTo("secret"));

		var cookie = harness.HttpContextAccessor.HttpContext!.Response.Headers.SetCookie.ToString();
		Assert.That(cookie, Does.Contain($"{BffAuthenticationDefaults.SessionCookieName}={session.Id}"));
		Assert.That(cookie, Does.Contain("httponly").IgnoreCase);
		Assert.That(cookie, Does.Contain("samesite=lax").IgnoreCase);
		Assert.That(cookie, Does.Not.Contain("api-token"));
		Assert.That(cookie, Does.Not.Contain("api-refresh"));
	}

	[Test]
	public void LoginAsync_ThrowsApiExceptionAndDoesNotCreateSessionOnFailure()
	{
		var harness = CreateLoginHarness(failLogin: true);

		var exception = Assert.ThrowsAsync<ApiException>(async () => await harness.Accounts.LoginAsync("user@example.com", "wrong"));

		Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		Assert.That(exception.Message, Is.EqualTo("Invalid credentials"));
		Assert.That(harness.Store.Count, Is.Zero);
		Assert.That(harness.HttpContextAccessor.HttpContext!.Response.Headers.SetCookie.ToString(), Is.Empty);
	}

	[Test]
	public async Task RegisterAsync_PostsUserNameEmailAndPassword()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.OK));

		await harness.Accounts.RegisterAsync(" new@example.com ", " newuser ", "pw");

		var request = harness.Handler.Requests.Single();
		Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
		Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/register"));
		using var body = JsonDocument.Parse(harness.Handler.Bodies[0]!);
		Assert.That(body.RootElement.GetProperty("email").GetString(), Is.EqualTo("new@example.com"));
		Assert.That(body.RootElement.GetProperty("userName").GetString(), Is.EqualTo("newuser"));
		Assert.That(body.RootElement.GetProperty("password").GetString(), Is.EqualTo("pw"));
	}

	[Test]
	public async Task PasswordAndEmailFlows_CallIdentityEndpoints()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.OK));

		await harness.Accounts.ForgotPasswordAsync("a@example.com");
		await harness.Accounts.ResetPasswordAsync("a@example.com", "code+1", "newpw");
		await harness.Accounts.ResendConfirmationAsync("a@example.com");
		await harness.Accounts.ConfirmEmailAsync("u1", "c+1", "new@example.com");

		var requests = harness.Handler.Requests;
		Assert.That(requests.Select(r => r.RequestUri!.AbsolutePath), Is.EqualTo(new[]
		{
			"/v2/identity/forgotPassword",
			"/v2/identity/resetPassword",
			"/v2/identity/resendConfirmationEmail",
			"/v2/identity/confirmEmail",
		}));
		Assert.That(requests[3].Method, Is.EqualTo(HttpMethod.Get));
		Assert.That(requests[3].RequestUri!.Query, Is.EqualTo("?userId=u1&code=c%2B1&changedEmail=new%40example.com"));
		using var resetBody = JsonDocument.Parse(harness.Handler.Bodies[1]!);
		Assert.That(resetBody.RootElement.GetProperty("resetCode").GetString(), Is.EqualTo("code+1"));
		Assert.That(resetBody.RootElement.GetProperty("newPassword").GetString(), Is.EqualTo("newpw"));
	}

	[Test]
	public async Task UpdateDisplayNameAsync_UsesBearerAndUpdatesSessionUser()
	{
		var user = TestFactory.User(id: 3, userName: "Old Name");
		var harness = new BffHarness(request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Put));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/manage/profile"));
			Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
			return RecordingHandler.Json(new DtoUserEntry(3, "New Name"));
		});
		var session = TestFactory.AddSession(harness.Store, user);
		harness.UseSession(session);

		var updated = await harness.Accounts.UpdateDisplayNameAsync("New Name");

		Assert.That(updated, Is.EqualTo("New Name"));
		Assert.That(session.User.UserName, Is.EqualTo("New Name"));
		using var body = JsonDocument.Parse(harness.Handler.Bodies[0]!);
		Assert.That(body.RootElement.GetProperty("userName").GetString(), Is.EqualTo("New Name"));
	}

	[Test]
	public async Task AccountInfoMethods_RoundTripInfo()
	{
		var harness = new BffHarness(request =>
		{
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/manage/info"));
			if (request.Method == HttpMethod.Post)
			{
				Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
				return RecordingHandler.Json(new InfoResponse("new@example.com", false));
			}

			return RecordingHandler.Json(new InfoResponse("old@example.com", true));
		});
		harness.UseSession(TestFactory.AddSession(harness.Store));

		var info = await harness.Accounts.GetInfoAsync();
		var changed = await harness.Accounts.ChangeInfoAsync(new InfoRequest("new@example.com", null, "newpw"));

		Assert.That(info.Email, Is.EqualTo("old@example.com"));
		Assert.That(info.IsEmailConfirmed, Is.True);
		Assert.That(changed.Email, Is.EqualTo("new@example.com"));
		Assert.That(changed.IsEmailConfirmed, Is.False);
		using var body = JsonDocument.Parse(harness.Handler.Bodies[1]!);
		Assert.That(body.RootElement.GetProperty("newEmail").GetString(), Is.EqualTo("new@example.com"));
		Assert.That(body.RootElement.GetProperty("newPassword").GetString(), Is.EqualTo("newpw"));
	}

	[Test]
	public async Task DeleteOwnAccountAsync_RemovesSessionAndCookie()
	{
		var harness = new BffHarness(request =>
		{
			Assert.That(request.Method, Is.EqualTo(HttpMethod.Delete));
			Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/v2/identity/manage/account"));
			Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer access-token"));
			return new HttpResponseMessage(HttpStatusCode.NoContent);
		});
		var session = TestFactory.AddSession(harness.Store);
		var context = (DefaultHttpContext)harness.UseSession(session);

		await harness.Accounts.DeleteOwnAccountAsync();

		Assert.That(harness.Store.Count, Is.Zero);
		var cookie = context.Response.Headers.SetCookie.ToString();
		Assert.That(cookie, Does.Contain(BffAuthenticationDefaults.SessionCookieName));
		Assert.That(cookie, Does.Contain("expires=").IgnoreCase);
	}

	[Test]
	public void SignOut_RemovesSessionAndCookiesWhenContextPresent()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.OK));
		var session = TestFactory.AddSession(harness.Store);
		var context = (DefaultHttpContext)harness.UseSession(session);

		harness.Accounts.SignOut();

		Assert.That(harness.Store.Count, Is.Zero);
		Assert.That(context.Response.Headers.SetCookie.ToString(), Does.Contain("expires=").IgnoreCase);

		harness.HttpContextAccessor.HttpContext = null;
		harness.Accounts.SignOut();
	}

	[Test]
	public async Task TryRefreshAsync_ReturnsFalseWithoutRefreshTokenAndDoesNotCallApi()
	{
		var harness = new BffHarness(_ => throw new InvalidOperationException("No HTTP call expected"));
		var session = TestFactory.AddSession(harness.Store, refreshToken: null);

		Assert.That(await harness.Accounts.TryRefreshAsync(session, session.AccessToken), Is.False);
		Assert.That(harness.Handler.Requests, Is.Empty);
	}

	[Test]
	public async Task TryRefreshAsync_ReturnsFalseWhenRefreshFailsAndKeepsOldToken()
	{
		var harness = new BffHarness(_ => new HttpResponseMessage(HttpStatusCode.Unauthorized));
		var session = TestFactory.AddSession(harness.Store, accessToken: "old", refreshToken: "bad-refresh");

		Assert.That(await harness.Accounts.TryRefreshAsync(session, "old"), Is.False);
		Assert.That(session.AccessToken, Is.EqualTo("old"));
	}

	[Test]
	public void AuthenticatedMethods_WithoutSessionThrowUnauthorized()
	{
		var harness = new BffHarness(_ => throw new InvalidOperationException("No HTTP call expected"));

		var exception = Assert.ThrowsAsync<ApiException>(async () => await harness.Accounts.GetInfoAsync());

		Assert.That(exception!.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
		Assert.That(harness.Handler.Requests, Is.Empty);
	}
}