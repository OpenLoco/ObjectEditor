using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ObjectService.Identity.ExternalAuth;

namespace ObjectService.Tests.Integration;

/// <summary>
/// Hosts the API with real authentication enabled (the dev-bypass scheme disabled) and the
/// Development/Testing stub OAuth provider active, so the full challenge/callback/handoff flow can
/// be exercised over HTTP without real Discord credentials.
/// </summary>
public class ExternalAuthIntegrationFactory : TestWebApplicationFactory<Program>
{
	public const string BffClientId = "objectservice-web-test";
	public const string BffClientSecret = "test-bff-client-secret-value";
	public const string BffCallbackUri = "https://web.objectservice.test/bff/auth/callback";
	public const string BffManageUri = "https://web.objectservice.test/account/manage";

	protected virtual bool BffConfigured => true;

	/// <summary>Overridden by tests that assert the host refuses to start outside Development/Testing.</summary>
	protected virtual string EnvironmentName => "Development";

	protected override IEnumerable<KeyValuePair<string, string?>> AdditionalConfiguration
	{
		get
		{
			foreach (var pair in base.AdditionalConfiguration)
			{
				yield return pair;
			}

			yield return new("ObjectService:DisableAuthentication", "False");
			yield return new("ExternalAuth:TestProvider:Enabled", "True");
			yield return new("BffClient:Id", BffConfigured ? BffClientId : string.Empty);
			yield return new("BffClient:Secret", BffConfigured ? BffClientSecret : string.Empty);
			yield return new("BffClient:CallbackUri", BffConfigured ? BffCallbackUri : string.Empty);
			yield return new("BffClient:ManageUri", BffConfigured ? BffManageUri : string.Empty);
			// Route tests issue many requests; keep the limiter out of the way.
			yield return new("ObjectService:RateLimiter:TokenLimit", "100000");
			yield return new("ObjectService:RateLimiter:QueueLimit", "100000");
			yield return new("ObjectService:RateLimiter:TokensReplenishedPerPeriod", "100000");
		}
	}

	protected override void ConfigureWebHost(IWebHostBuilder builder)
	{
		_ = builder.UseEnvironment(EnvironmentName);
		base.ConfigureWebHost(builder);

		_ = builder.ConfigureTestServices(services =>
		{
			// The stub OAuth handler builds its token/userinfo URLs from the incoming request
			// (http://localhost under TestServer), so route its backchannel back through the test server.
			_ = services.PostConfigure<OAuthOptions>(ExternalAuthConstants.TestProviderScheme, options =>
			{
				options.Backchannel = new HttpClient(new ForwardingHandler(() => Server.CreateHandler()))
				{
					Timeout = options.BackchannelTimeout,
				};
			});
		});
	}

	private sealed class ForwardingHandler(Func<HttpMessageHandler> innerFactory) : HttpMessageHandler
	{
		private HttpMessageInvoker? _inner;

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			_inner ??= new HttpMessageInvoker(innerFactory(), disposeHandler: true);
			request.RequestUri = new Uri("http://localhost" + request.RequestUri!.PathAndQuery);
			return _inner.SendAsync(request, cancellationToken);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_inner?.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}

/// <summary>
/// Hosts the API in Development with the external auth stub enabled but no BFF client configured.
/// Startup is expected to fail validation rather than run with a half-configured handoff flow.
/// </summary>
public sealed class ExternalAuthUnconfiguredBffFactory : ExternalAuthIntegrationFactory
{
	protected override bool BffConfigured => false;
}

/// <summary>
/// Hosts the API in Production with the Development/Testing stub provider still enabled.
/// Startup is expected to fail validation.
/// </summary>
public sealed class ProductionExternalAuthTestProviderFactory : ExternalAuthIntegrationFactory
{
	protected override string EnvironmentName => "Production";

	protected override IEnumerable<KeyValuePair<string, string?>> AdditionalConfiguration
	{
		get
		{
			foreach (var pair in base.AdditionalConfiguration)
			{
				yield return pair;
			}

			// Set explicitly so the failure under test is the test-provider guard, not the missing JWT key.
			yield return new("JwtSettings:Key", "production-startup-guard-test-signing-key-0123456789abcdef");
		}
	}
}
