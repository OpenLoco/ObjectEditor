using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Definitions.DTO.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

internal sealed class TestAuthenticationStateProvider(ClaimsPrincipal? user = null) : AuthenticationStateProvider
{
	private readonly ClaimsPrincipal principal = user ?? new ClaimsPrincipal(new ClaimsIdentity());

	public override Task<AuthenticationState> GetAuthenticationStateAsync()
		=> Task.FromResult(new AuthenticationState(principal));
}

internal sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
	public List<HttpRequestMessage> Requests { get; } = [];
	public List<string?> Bodies { get; } = [];

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		Requests.Add(request);
		Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
		return responder(request);
	}

	public static HttpResponseMessage Json(object? body, HttpStatusCode status = HttpStatusCode.OK)
		=> new(status)
		{
			Content = new StringContent(JsonSerializer.Serialize(body, JsonDefaults.Web), Encoding.UTF8, "application/json"),
		};

	public static HttpResponseMessage Problem(string json, HttpStatusCode status = HttpStatusCode.BadRequest)
		=> new(status) { Content = new StringContent(json, Encoding.UTF8, "application/problem+json") };
}

internal sealed class TestNavigationManager : NavigationManager
{
	public TestNavigationManager(string baseUri = "http://localhost/", string uri = "http://localhost/")
	{
		Initialize(baseUri, uri);
	}

	public string? LastNavigatedUri { get; private set; }

	protected override void NavigateToCore(string uri, bool forceLoad)
	{
		LastNavigatedUri = uri;
	}

	protected override void NavigateToCore(string uri, NavigationOptions options)
	{
		LastNavigatedUri = uri;
	}
}

internal sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
	public T CurrentValue => value;
	public T Get(string? name) => value;
	public IDisposable? OnChange(Action<T, string?> listener) => null;
}

internal static class TestFactory
{
	public static DtoCurrentUser User(
		ulong id = 1,
		string userName = "tester",
		string email = "tester@example.com",
		bool confirmed = true,
		string[]? roles = null,
		string[]? permissions = null)
		=> new(id, userName, email, confirmed, roles ?? [], permissions ?? []);

	public static BffSession AddSession(
		BffSessionStore store,
		DtoCurrentUser? user = null,
		string accessToken = "access-token",
		string? refreshToken = "refresh-token")
		=> store.Create(user ?? User(), new TokenResponse("Bearer", accessToken, 3600, refreshToken));

	public static DefaultHttpContext CreateContext()
		=> new();

	public static DefaultHttpContext CreateContextForSession(BffSession session)
	{
		var context = new DefaultHttpContext();
		context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(BffClaimTypes.SessionId, session.Id)]));
		return context;
	}

	public static async Task<BffSessionAuthenticationHandler> CreateAuthenticationHandler(HttpContext context, BffSessionStore store)
	{
		var handler = new BffSessionAuthenticationHandler(
			new StaticOptionsMonitor<AuthenticationSchemeOptions>(new AuthenticationSchemeOptions()),
			NullLoggerFactory.Instance,
			System.Text.Encodings.Web.UrlEncoder.Default,
			store);

		await ((IAuthenticationHandler)handler).InitializeAsync(
			new AuthenticationScheme(BffAuthenticationDefaults.SchemeName, null, typeof(BffSessionAuthenticationHandler)),
			context);
		return handler;
	}
}

internal sealed class BffHarness
{
	public BffSessionStore Store { get; } = new();
	public HttpContextAccessor HttpContextAccessor { get; } = new();
	public TestNavigationManager Navigation { get; } = new();
	public RecordingHandler Handler { get; }
	public HttpClient Http { get; }
	public BffSessionAccessor SessionAccessor { get; }
	public BffAccountService Accounts { get; }
	public ObjectServiceApiClient Api { get; }
	public IdentityRedirectManager Redirects { get; }

	public BffHarness(Func<HttpRequestMessage, HttpResponseMessage> responder)
	{
		Handler = new RecordingHandler(responder);
		Http = new HttpClient(Handler) { BaseAddress = new Uri("http://localhost") };
		SessionAccessor = new BffSessionAccessor(HttpContextAccessor, Store, new TestAuthenticationStateProvider());
		Accounts = new BffAccountService(
			Http,
			Store,
			SessionAccessor,
			HttpContextAccessor,
			Options.Create(new BffClientOptions { Id = "objectservice-web-dev", Secret = "test-secret" }));
		Api = new ObjectServiceApiClient(Http, SessionAccessor, Accounts);
		Redirects = new IdentityRedirectManager(Navigation);
	}

	public HttpContext UseSession(BffSession session)
	{
		var context = TestFactory.CreateContextForSession(session);
		HttpContextAccessor.HttpContext = context;
		return context;
	}
}