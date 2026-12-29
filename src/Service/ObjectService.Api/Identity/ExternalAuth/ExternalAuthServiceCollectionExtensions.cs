using AspNet.Security.OAuth.Discord;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Security.Claims;
using System.Text.Json;

namespace ObjectService.Identity.ExternalAuth;

/// <summary>
/// Registers the external OAuth2 sign-in providers (Discord in production, an opt-in stub provider in
/// Development/Testing only) together with the provider-agnostic handoff, BFF exchange and account
/// linking services. Configuration is validated up front so misconfiguration fails at startup.
/// </summary>
public static class ExternalAuthServiceCollectionExtensions
{
	public static IServiceCollection AddObjectServiceExternalAuth(
		this IServiceCollection services,
		AuthenticationBuilder authenticationBuilder,
		IConfiguration configuration,
		IHostEnvironment environment)
	{
		ExternalAuthConfiguration.Validate(configuration, environment);

		_ = services.Configure<DiscordProviderOptions>(configuration.GetSection(DiscordProviderOptions.SectionName));
		_ = services.Configure<BffClientOptions>(configuration.GetSection(BffClientOptions.SectionName));
		_ = services.Configure<ExternalAuthOptions>(configuration.GetSection(ExternalAuthOptions.SectionName));
		_ = services.Configure<TestProviderOptions>(configuration.GetSection($"{ExternalAuthOptions.SectionName}:TestProvider"));
		services.TryAddSingleton<TimeProvider>(TimeProvider.System);

		var dataProtection = services.AddDataProtection();
		dataProtection.SetApplicationName("ObjectService");
		var keysPath = configuration["DataProtection:KeysPath"];
		if (!string.IsNullOrWhiteSpace(keysPath))
		{
			_ = dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
		}

		var devOrTest = ExternalAuthConfiguration.IsDevelopmentOrTesting(environment);
		var discord = configuration.GetSection(DiscordProviderOptions.SectionName).Get<DiscordProviderOptions>() ?? new DiscordProviderOptions();
		var testProviderActive = ExternalAuthConfiguration.IsTestProviderActive(configuration, environment);

		if (ExternalAuthConfiguration.IsDiscordUsable(discord))
		{
			_ = services.AddSingleton<IExternalIdentityProvider>(DiscordExternalIdentityProvider.Instance);
			_ = authenticationBuilder.AddDiscord(
				DiscordExternalIdentityProvider.DefaultDescriptor.Scheme,
				DiscordExternalIdentityProvider.DefaultDescriptor.DisplayName,
				options => ConfigureDiscord(options, discord, devOrTest));
		}

		if (testProviderActive)
		{
			_ = services.AddAntiforgery();
			_ = services.AddSingleton<IExternalIdentityProvider>(TestExternalIdentityProvider.Instance);
			_ = services.AddSingleton<ITestOAuthProviderStore, TestOAuthProviderStore>();
			_ = authenticationBuilder.AddOAuth<OAuthOptions, TestOAuthHandler>(
				TestExternalIdentityProvider.DefaultDescriptor.Scheme,
				TestExternalIdentityProvider.DefaultDescriptor.DisplayName,
				options => ConfigureTestProvider(options, devOrTest));
		}

		_ = services.AddSingleton<IExternalAuthProviderRegistry, ExternalAuthProviderRegistry>();
		_ = services.AddSingleton<IBffClientAuthenticator, BffClientAuthenticator>();
		_ = services.AddSingleton<IIdentityTokenIssuer, IdentityTokenIssuer>();
		_ = services.AddScoped<IHandoffCodeService, HandoffCodeService>();
		_ = services.AddScoped<IExternalLoginService, ExternalLoginService>();

		return services;
	}

	private static void ConfigureDiscord(DiscordAuthenticationOptions options, DiscordProviderOptions config, bool devOrTest)
	{
		var descriptor = DiscordExternalIdentityProvider.DefaultDescriptor;
		options.ClientId = config.ClientId;
		options.ClientSecret = config.ClientSecret;
		options.CallbackPath = new PathString(descriptor.CallbackPath);
		options.Scope.Clear();
		options.Scope.Add("identify");
		options.UsePkce = true;
		options.SaveTokens = false;

		if (!string.IsNullOrWhiteSpace(config.AuthorizationEndpoint))
		{
			options.AuthorizationEndpoint = config.AuthorizationEndpoint;
		}

		if (!string.IsNullOrWhiteSpace(config.TokenEndpoint))
		{
			options.TokenEndpoint = config.TokenEndpoint;
		}

		if (!string.IsNullOrWhiteSpace(config.UserInformationEndpoint))
		{
			options.UserInformationEndpoint = config.UserInformationEndpoint;
		}

		options.CorrelationCookie = BuildCorrelationCookie(descriptor.Key, devOrTest);
		options.Events.OnCreatingTicket = HandleCreatingTicketAsync;
		options.Events.OnTicketReceived = ExternalAuthCallbackHandler.HandleTicketReceivedAsync;
		options.Events.OnRemoteFailure = ExternalAuthCallbackHandler.HandleRemoteFailureAsync;
		options.Events.OnAccessDenied = ExternalAuthCallbackHandler.HandleAccessDeniedAsync;
	}

	private static void ConfigureTestProvider(OAuthOptions options, bool devOrTest)
	{
		var descriptor = TestExternalIdentityProvider.DefaultDescriptor;
		options.ClientId = ExternalAuthConstants.TestProviderClientId;
		options.ClientSecret = ExternalAuthConstants.TestProviderClientSecret;
		options.CallbackPath = new PathString(descriptor.CallbackPath);

		// The stub endpoints are resolved per-request inside TestOAuthHandler; these absolute values only
		// satisfy the OAuth handler's option validation.
		options.AuthorizationEndpoint = "https://test-provider.objectservice.invalid/authorize";
		options.TokenEndpoint = "https://test-provider.objectservice.invalid/token";
		options.UserInformationEndpoint = "https://test-provider.objectservice.invalid/userinfo";
		options.Scope.Clear();
		options.Scope.Add("identify");
		options.UsePkce = true;
		options.SaveTokens = false;

		options.CorrelationCookie = BuildCorrelationCookie(descriptor.Key, devOrTest);
		options.Events.OnCreatingTicket = HandleCreatingTicketAsync;
		options.Events.OnTicketReceived = ExternalAuthCallbackHandler.HandleTicketReceivedAsync;
		options.Events.OnRemoteFailure = ExternalAuthCallbackHandler.HandleRemoteFailureAsync;
		options.Events.OnAccessDenied = ExternalAuthCallbackHandler.HandleAccessDeniedAsync;
	}

	// Both Discord and the stub provider return identify payloads with id/username/global_name. Only the
	// stable provider key (id) and a display name are retained; email, avatar and tokens are discarded.
	private static Task HandleCreatingTicketAsync(OAuthCreatingTicketContext context)
	{
		if (context.Identity is not null && context.User.ValueKind == JsonValueKind.Object)
		{
			AddClaimIfMissing(context.Identity, ClaimTypes.NameIdentifier, ReadString(context.User, "id"));
			AddClaimIfMissing(context.Identity, ClaimTypes.Name, ReadString(context.User, "username"));
			AddClaimIfMissing(context.Identity, ExternalAuthConstants.DiscordGlobalNameClaimType, ReadString(context.User, "global_name"));
		}

		return Task.CompletedTask;
	}

	private static string? ReadString(JsonElement element, string property) =>
		element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static void AddClaimIfMissing(ClaimsIdentity identity, string type, string? value)
	{
		if (string.IsNullOrWhiteSpace(value) || identity.HasClaim(c => c.Type == type))
		{
			return;
		}

		identity.AddClaim(new Claim(type, value));
	}

	private static CookieBuilder BuildCorrelationCookie(string providerKey, bool devOrTest) => new()
	{
		// __Host- requires Secure, Path=/ and no Domain; browsers refuse it over plain HTTP so it is only
		// used outside Development/Testing where HTTPS is mandatory.
		Name = devOrTest ? $"objectservice.{providerKey}.correlation" : $"__Host-objectservice.{providerKey}.correlation",
		HttpOnly = true,
		SameSite = SameSiteMode.Lax,
		IsEssential = true,
		SecurePolicy = devOrTest ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always,
		MaxAge = TimeSpan.FromMinutes(10),
	};
}