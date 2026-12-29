using System.Security.Claims;
using Definitions.DTO.Identity;
using Definitions.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class BffAuthenticationTests
{
	[Test]
	public void SessionStore_CreatesOpaqueSessionIdsAndRemovesThem()
	{
		var store = new BffSessionStore();
		var first = TestFactory.AddSession(store);
		var second = TestFactory.AddSession(store);

		Assert.That(first.Id, Is.Not.EqualTo(second.Id));
		Assert.That(first.Id, Does.Not.Contain("+").And.Not.Contain("/").And.Not.Contain("="));
		Assert.That(first.AccessToken, Is.EqualTo("access-token"));
		Assert.That(store.Count, Is.EqualTo(2));
		Assert.That(store.TryGet(first.Id, out var fetched), Is.True);
		Assert.That(fetched, Is.SameAs(first));

		store.Remove(first.Id);
		Assert.That(store.TryGet(first.Id, out _), Is.False);
		Assert.That(store.TryGet("unknown", out _), Is.False);
	}

	[Test]
	public void SessionStore_UsesDefaultHourWhenExpiresInNotPositive()
	{
		var store = new BffSessionStore();
		var before = DateTimeOffset.UtcNow;
		var session = store.Create(TestFactory.User(), new TokenResponse("Bearer", "token", 0, null));

		Assert.That(session.AccessTokenExpiresAt, Is.GreaterThanOrEqualTo(before.AddMinutes(59)));
		Assert.That(session.AccessTokenExpiresAt, Is.LessThanOrEqualTo(DateTimeOffset.UtcNow.AddSeconds(3601)));
	}

	[Test]
	public void BuildClaims_IncludesIdentityRolesPermissionsAndSessionId()
	{
		var session = new BffSession(
			"sid-123",
			TestFactory.User(id: 7, userName: "alice", email: "alice@example.com", confirmed: true,
				roles: ["Admin", "Curator"],
				permissions: [LocoPermissions.TagsManage, LocoPermissions.ObjectPacksCreate]),
			"token",
			"refresh",
			DateTimeOffset.UtcNow.AddHours(1),
			DateTimeOffset.UtcNow.AddDays(1));

		var claims = BffSessionAuthenticationHandler.BuildClaims(session);

		Assert.That(claims.Single(c => c.Type == ClaimTypes.NameIdentifier).Value, Is.EqualTo("7"));
		Assert.That(claims.Single(c => c.Type == ClaimTypes.Name).Value, Is.EqualTo("alice"));
		Assert.That(claims.Single(c => c.Type == ClaimTypes.Email).Value, Is.EqualTo("alice@example.com"));
		Assert.That(claims.Single(c => c.Type == BffClaimTypes.SessionId).Value, Is.EqualTo("sid-123"));
		Assert.That(claims.Single(c => c.Type == BffClaimTypes.EmailConfirmed).Value, Is.EqualTo("true"));
		Assert.That(claims.Where(c => c.Type == ClaimTypes.Role).Select(c => c.Value), Is.EqualTo(new[] { "Admin", "Curator" }));
		Assert.That(claims.Where(c => c.Type == LocoPermissions.ClaimType).Select(c => c.Value), Is.EqualTo(new[] { LocoPermissions.TagsManage, LocoPermissions.ObjectPacksCreate }));
	}

	[Test]
	public void BuildClaims_OmitsEmailConfirmedWhenUnconfirmedAndDoesNotLeakTokens()
	{
		var session = new BffSession(
			"sid-123",
			TestFactory.User(confirmed: false),
			"secret-access-token",
			"secret-refresh-token",
			DateTimeOffset.UtcNow.AddHours(1),
			DateTimeOffset.UtcNow.AddDays(1));

		var claims = BffSessionAuthenticationHandler.BuildClaims(session);

		Assert.That(claims.Any(c => c.Type == BffClaimTypes.EmailConfirmed), Is.False);
		Assert.That(claims.Any(c => c.Value.Contains("secret-", StringComparison.Ordinal)), Is.False);
	}

	[Test]
	public async Task Handler_ReturnsSuccessForValidSessionCookie()
	{
		var store = new BffSessionStore();
		var session = TestFactory.AddSession(store, TestFactory.User(userName: "bob", roles: ["Admin"]));
		var context = new DefaultHttpContext();
		context.Request.Headers.Cookie = $"{BffAuthenticationDefaults.SessionCookieName}={session.Id}";
		var handler = await TestFactory.CreateAuthenticationHandler(context, store);

		var result = await handler.AuthenticateAsync();

		Assert.That(result.Succeeded, Is.True);
		Assert.That(result.Principal?.Identity?.Name, Is.EqualTo("bob"));
		Assert.That(result.Principal?.IsInRole("Admin"), Is.True);
		Assert.That(result.Principal?.FindFirstValue(BffClaimTypes.SessionId), Is.EqualTo(session.Id));
	}

	[Test]
	public async Task Handler_FailsForUnknownCookieAndNoResultWithoutCookie()
	{
		var store = new BffSessionStore();
		var anonymousContext = new DefaultHttpContext();
		var anonymousHandler = await TestFactory.CreateAuthenticationHandler(anonymousContext, store);
		Assert.That((await anonymousHandler.AuthenticateAsync()).None, Is.True);

		var unknownContext = new DefaultHttpContext();
		unknownContext.Request.Headers.Cookie = $"{BffAuthenticationDefaults.SessionCookieName}=bogus";
		var unknownHandler = await TestFactory.CreateAuthenticationHandler(unknownContext, store);
		Assert.That((await unknownHandler.AuthenticateAsync()).Failure, Is.Not.Null);
	}

	[Test]
	public async Task Handler_ChallengeRedirectsGetRequestsToLoginWithReturnUrl()
	{
		var store = new BffSessionStore();
		var context = new DefaultHttpContext();
		context.Request.Method = HttpMethods.Get;
		context.Request.Path = "/objects";
		context.Request.QueryString = new QueryString("?page=2");
		var handler = await TestFactory.CreateAuthenticationHandler(context, store);

		await ((IAuthenticationHandler)handler).ChallengeAsync(new AuthenticationProperties());

		Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status302Found));
		Assert.That(context.Response.Headers.Location.ToString(), Is.EqualTo("/account/login?returnUrl=%2Fobjects%3Fpage%3D2"));
	}

	[Test]
	public async Task Handler_ChallengeReturns401ForBffAndNonGetRequests()
	{
		var store = new BffSessionStore();
		foreach (var (method, path) in new[] { (HttpMethods.Get, "/bff/status"), (HttpMethods.Post, "/objects") })
		{
			var context = new DefaultHttpContext();
			context.Request.Method = method;
			context.Request.Path = path;
			var handler = await TestFactory.CreateAuthenticationHandler(context, store);

			await ((IAuthenticationHandler)handler).ChallengeAsync(new AuthenticationProperties());

			Assert.That(context.Response.StatusCode, Is.EqualTo(StatusCodes.Status401Unauthorized), $"{method} {path}");
		}
	}

	[Test]
	public async Task Handler_ForbiddenRedirectsGetAndReturns403ForMutations()
	{
		var store = new BffSessionStore();
		var getContext = new DefaultHttpContext();
		getContext.Request.Method = HttpMethods.Get;
		getContext.Request.Path = "/manage/users";
		var getHandler = await TestFactory.CreateAuthenticationHandler(getContext, store);
		await ((IAuthenticationHandler)getHandler).ForbidAsync(new AuthenticationProperties());
		Assert.That(getContext.Response.StatusCode, Is.EqualTo(StatusCodes.Status302Found));
		Assert.That(getContext.Response.Headers.Location.ToString(), Is.EqualTo("/account/access-denied"));

		var postContext = new DefaultHttpContext();
		postContext.Request.Method = HttpMethods.Post;
		postContext.Request.Path = "/objects";
		var postHandler = await TestFactory.CreateAuthenticationHandler(postContext, store);
		await ((IAuthenticationHandler)postHandler).ForbidAsync(new AuthenticationProperties());
		Assert.That(postContext.Response.StatusCode, Is.EqualTo(StatusCodes.Status403Forbidden));
	}

	[Test]
	public async Task AccountService_DevLoginAcceptsTokenInAuthorizationHeader()
	{
		var harness = new BffHarness(request =>
		{
			if (request.Method == HttpMethod.Post && request.RequestUri!.AbsolutePath == "/v2/identity/dev-login")
			{
				var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK);
				response.Headers.TryAddWithoutValidation("Authorization", "Bearer dev-token");
				return response;
			}

			if (request.RequestUri!.AbsolutePath == "/v2/identity/manage/me")
			{
				Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer dev-token"));
				return RecordingHandler.Json(TestFactory.User(userName: "developer"));
			}

			throw new InvalidOperationException($"Unexpected request {request.Method} {request.RequestUri}");
		});
		harness.HttpContextAccessor.HttpContext = TestFactory.CreateContext();

		var session = await harness.Accounts.DevLoginAsync();

		Assert.That(session.AccessToken, Is.EqualTo("dev-token"));
		Assert.That(session.User.UserName, Is.EqualTo("developer"));
		Assert.That(harness.Store.Count, Is.EqualTo(1));
	}
}