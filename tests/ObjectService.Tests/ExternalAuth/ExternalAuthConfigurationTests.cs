using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;

namespace Tests.ExternalAuth;

[TestFixture]
public class ExternalAuthConfigurationTests
{
	private sealed class FakeHostEnvironment(string environmentName) : IHostEnvironment
	{
		public string EnvironmentName { get; set; } = environmentName;
		public string ApplicationName { get; set; } = "Tests";
		public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
		public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
	}

	private static IConfiguration BuildConfig(IEnumerable<(string Key, string? Value)> values)
		=> new ConfigurationBuilder()
			// Later entries override earlier ones, so callers can append overrides without duplicate-key errors.
			.AddInMemoryCollection(values
				.GroupBy(v => v.Key, StringComparer.OrdinalIgnoreCase)
				.Select(g => g.Last())
				.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
			.Build();

	private static IHostEnvironment Env(string name) => new FakeHostEnvironment(name);

	private static readonly (string, string?)[] ValidDiscord =
	[
		("Discord:Enabled", "true"),
		("Discord:ClientId", "123456789012345678"),
		("Discord:ClientSecret", "discord-secret-value"),
	];

	private static readonly (string, string?)[] ValidBff =
	[
		("BffClient:Id", "objectservice-web"),
		("BffClient:Secret", "bff-secret-value"),
		("BffClient:CallbackUri", "https://objects.example.com/bff/auth/callback"),
	];

	[TestCase("Development")]
	[TestCase("Testing")]
	public void TestProvider_AllowedInDevelopmentAndTesting(string environment)
	{
		var config = BuildConfig([.. ValidBff, ("ExternalAuth:TestProvider:Enabled", "true")]);

		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env(environment)));
	}

	[TestCase("Production")]
	[TestCase("Staging")]
	public void TestProvider_OutsideDevelopmentOrTesting_Throws(string environment)
	{
		var config = BuildConfig([.. ValidBff, ("ExternalAuth:TestProvider:Enabled", "true")]);

		var ex = Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env(environment)));
		Assert.That(ex!.Message, Does.Contain("TestProvider"));
	}

	[Test]
	public void IsTestProviderActive_IsFalseOutsideDevelopmentAndTesting()
	{
		var config = BuildConfig([("ExternalAuth:TestProvider:Enabled", "true")]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ExternalAuthConfiguration.IsTestProviderActive(config, Env("Production")), Is.False);
			Assert.That(ExternalAuthConfiguration.IsTestProviderActive(config, Env("Development")), Is.True);
			Assert.That(ExternalAuthConfiguration.IsTestProviderActive(config, Env("Testing")), Is.True);
			Assert.That(ExternalAuthConfiguration.IsTestProviderActive(BuildConfig([]), Env("Development")), Is.False);
		}
	}

	[Test]
	public void DiscordEnabled_WithRealCredentials_IsValid()
	{
		var config = BuildConfig([.. ValidDiscord, .. ValidBff]);

		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("placeholder")]
	[TestCase("your-client-id")]
	[TestCase("<client-id>")]
	public void DiscordEnabled_WithMissingOrPlaceholderSecret_ThrowsInProduction(string? secret)
	{
		var config = BuildConfig([
			("Discord:Enabled", "true"),
			("Discord:ClientId", "123456789012345678"),
			("Discord:ClientSecret", secret),
			.. ValidBff,
		]);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
	}

	[Test]
	public void DiscordEnabled_WithPlaceholderSecret_AllowsStartupInDevelopment()
	{
		var config = BuildConfig([
			("Discord:Enabled", "true"),
			("Discord:ClientId", "placeholder-id"),
			("Discord:ClientSecret", "placeholder-secret"),
			.. ValidBff,
		]);

		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[Test]
	public void DiscordEnabled_WithoutBffClient_ThrowsEvenInDevelopment()
	{
		var config = BuildConfig(ValidDiscord);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[TestCase("BffClient:Id", "")]
	[TestCase("BffClient:Id", "your-bff-id")]
	[TestCase("BffClient:Secret", "")]
	[TestCase("BffClient:Secret", "change-me")]
	public void ExternalEnabled_WithMissingOrPlaceholderBffSecret_Throws(string key, string value)
	{
		var config = BuildConfig([
			.. ValidDiscord,
			("BffClient:Id", "objectservice-web"),
			("BffClient:Secret", "bff-secret-value"),
			("BffClient:CallbackUri", "https://objects.example.com/bff/auth/callback"),
			(key, value),
		]);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("http://objects.example.com/bff/auth/callback")]
	[TestCase("not-a-url")]
	public void ExternalEnabled_WithInvalidCallbackUri_ThrowsInProduction(string? callbackUri)
	{
		var config = BuildConfig([
			.. ValidDiscord,
			("BffClient:Id", "objectservice-web"),
			("BffClient:Secret", "bff-secret-value"),
			("BffClient:CallbackUri", callbackUri),
		]);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
	}

	[Test]
	public void ExternalEnabled_AllowsHttpCallbackUriInDevelopment()
	{
		var config = BuildConfig([
			.. ValidDiscord,
			("BffClient:Id", "objectservice-web"),
			("BffClient:Secret", "bff-secret-value"),
			("BffClient:CallbackUri", "http://localhost:7173/bff/auth/callback"),
		]);

		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[TestCase("https://objects.example.com")]
	[TestCase("http://localhost:7173/account/manage")]
	public void ExternalEnabled_WithInvalidManageUri_ThrowsInProduction(string manageUri)
	{
		var config = BuildConfig([
			.. ValidDiscord,
			.. ValidBff,
			("BffClient:ManageUri", manageUri),
		]);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
	}

	[Test]
	public void DiscordEndpointOverrides_OutsideDevelopmentOrTesting_Throw()
	{
		foreach (var key in new[] { "AuthorizationEndpoint", "TokenEndpoint", "UserInformationEndpoint" })
		{
			var config = BuildConfig([
				.. ValidDiscord,
				.. ValidBff,
				($"Discord:{key}", "https://discord.test/endpoint"),
			]);

			Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
		}
	}

	[Test]
	public void DiscordEndpointOverrides_RelativeUrlInDevelopment_Throw()
	{
		var config = BuildConfig([
			.. ValidDiscord,
			.. ValidBff,
			("Discord:AuthorizationEndpoint", "/relative"),
		]);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[Test]
	public void DiscordEndpointOverrides_AbsoluteHttpInDevelopment_AreAllowed()
	{
		var config = BuildConfig([
			.. ValidDiscord,
			.. ValidBff,
			("Discord:AuthorizationEndpoint", "http://localhost:5000/authorize"),
			("Discord:TokenEndpoint", "http://localhost:5000/token"),
			("Discord:UserInformationEndpoint", "http://localhost:5000/userinfo"),
		]);

		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[Test]
	public void BffSettings_WithPlaceholderSecret_ThrowsOutsideDevelopmentEvenWithoutExternalProvider()
	{
		var config = BuildConfig([
			("BffClient:Id", "objectservice-web"),
			("BffClient:Secret", "placeholder-secret"),
		]);

		Assert.Throws<InvalidOperationException>(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[Test]
	public void EmptyConfiguration_IsValidInAnyEnvironment()
	{
		var config = BuildConfig([]);

		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Production")));
		Assert.DoesNotThrow(() => ExternalAuthConfiguration.Validate(config, Env("Development")));
	}

	[TestCase(null, true)]
	[TestCase("", true)]
	[TestCase("   ", true)]
	[TestCase("placeholder", true)]
	[TestCase("change-me", true)]
	[TestCase("changeme", true)]
	[TestCase("replace-this", true)]
	[TestCase("your-secret", true)]
	[TestCase("<secret>", true)]
	[TestCase("TODO: add secret", true)]
	[TestCase("a-real-secret", false)]
	public void IsMissingOrPlaceholder_DetectsPlaceholders(string? value, bool expected)
	{
		Assert.That(ExternalAuthConfiguration.IsMissingOrPlaceholder(value), Is.EqualTo(expected));
	}

	[Test]
	public void IsDiscordUsable_RequiresEnabledAndRealCredentials()
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.That(ExternalAuthConfiguration.IsDiscordUsable(new DiscordProviderOptions { Enabled = true, ClientId = "123", ClientSecret = "real-secret" }), Is.True);
			Assert.That(ExternalAuthConfiguration.IsDiscordUsable(new DiscordProviderOptions { Enabled = false, ClientId = "123", ClientSecret = "real-secret" }), Is.False);
			Assert.That(ExternalAuthConfiguration.IsDiscordUsable(new DiscordProviderOptions { Enabled = true, ClientId = "123", ClientSecret = "" }), Is.False);
			Assert.That(ExternalAuthConfiguration.IsDiscordUsable(new DiscordProviderOptions { Enabled = true, ClientId = "placeholder", ClientSecret = "real-secret" }), Is.False);
		}
	}

	[Test]
	public void BffEffectiveManageUri_DefaultsToManagePageOnCallbackHost()
	{
		var options = new BffClientOptions { CallbackUri = "https://objects.example.com/bff/auth/callback" };
		Assert.That(options.EffectiveManageUri, Is.EqualTo("https://objects.example.com/account/manage"));

		var explicitOptions = new BffClientOptions
		{
			CallbackUri = "https://objects.example.com/bff/auth/callback",
			ManageUri = "https://objects.example.com/account",
		};
		Assert.That(explicitOptions.EffectiveManageUri, Is.EqualTo("https://objects.example.com/account"));
	}
}

