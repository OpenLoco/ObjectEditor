namespace ObjectService.Identity.ExternalAuth;

/// <summary>Startup validation for the external authentication configuration.</summary>
public static class ExternalAuthConfiguration
{
	public const string TestingEnvironmentName = "Testing";

	public static bool IsDevelopmentOrTesting(IHostEnvironment environment) =>
		environment.IsDevelopment() || environment.IsEnvironment(TestingEnvironmentName);

	public static bool IsMissingOrPlaceholder(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return true;
		}

		var trimmed = value.Trim();
		return trimmed.Contains("placeholder", StringComparison.OrdinalIgnoreCase)
			|| trimmed.Contains("change-me", StringComparison.OrdinalIgnoreCase)
			|| trimmed.Contains("changeme", StringComparison.OrdinalIgnoreCase)
			|| trimmed.Contains("replace", StringComparison.OrdinalIgnoreCase)
			|| trimmed.Contains("your-", StringComparison.OrdinalIgnoreCase)
			|| trimmed.StartsWith('<') || trimmed.EndsWith('>')
			|| trimmed.StartsWith("TODO", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>True when Discord OAuth is enabled and has usable (non-placeholder) credentials.</summary>
	public static bool IsDiscordUsable(DiscordProviderOptions options) =>
		options.Enabled && !IsMissingOrPlaceholder(options.ClientId) && !IsMissingOrPlaceholder(options.ClientSecret);

	/// <summary>True when the stub provider is enabled and the current environment permits it.</summary>
	public static bool IsTestProviderActive(IConfiguration configuration, IHostEnvironment environment) =>
		IsDevelopmentOrTesting(environment)
		&& configuration.GetValue<bool>($"{ExternalAuthOptions.SectionName}:TestProvider:Enabled");

	/// <summary>
	/// Validates the external auth configuration and fails fast in non-Development environments when a
	/// provider or BFF client is enabled with missing/placeholder secrets, or when test-provider/endpoint
	/// override settings leak outside Development/Testing.
	/// </summary>
	public static void Validate(IConfiguration configuration, IHostEnvironment environment)
	{
		var devOrTest = IsDevelopmentOrTesting(environment);
		var discord = configuration.GetSection(DiscordProviderOptions.SectionName).Get<DiscordProviderOptions>() ?? new DiscordProviderOptions();
		var bff = configuration.GetSection(BffClientOptions.SectionName).Get<BffClientOptions>() ?? new BffClientOptions();
		var testEnabled = configuration.GetValue<bool>($"{ExternalAuthOptions.SectionName}:TestProvider:Enabled");

		if (testEnabled && !devOrTest)
		{
			throw new InvalidOperationException("ExternalAuth:TestProvider:Enabled is only permitted in the Development or Testing environment.");
		}

		var overrides = new (string Key, string? Value)[]
		{
			($"{DiscordProviderOptions.SectionName}:AuthorizationEndpoint", discord.AuthorizationEndpoint),
			($"{DiscordProviderOptions.SectionName}:TokenEndpoint", discord.TokenEndpoint),
			($"{DiscordProviderOptions.SectionName}:UserInformationEndpoint", discord.UserInformationEndpoint),
		};

		foreach (var (key, value) in overrides)
		{
			if (string.IsNullOrWhiteSpace(value))
			{
				continue;
			}

			if (!devOrTest)
			{
				throw new InvalidOperationException($"{key} overrides are only permitted in the Development or Testing environment.");
			}

			if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
			{
				throw new InvalidOperationException($"{key} must be an absolute HTTP(S) URL.");
			}
		}

		if (discord.Enabled && !IsDiscordUsable(discord) && !environment.IsDevelopment())
		{
			throw new InvalidOperationException("Discord OAuth is enabled but Discord:ClientId or Discord:ClientSecret is missing or still a placeholder. Configure real credentials via user-secrets or environment variables.");
		}

		var externalEnabled = IsDiscordUsable(discord) || testEnabled;
		var bffSettingsPresent = !string.IsNullOrWhiteSpace(bff.Id)
			|| !string.IsNullOrWhiteSpace(bff.Secret)
			|| !string.IsNullOrWhiteSpace(bff.CallbackUri)
			|| !string.IsNullOrWhiteSpace(bff.ManageUri);

		if (externalEnabled || bffSettingsPresent)
		{
			if (IsMissingOrPlaceholder(bff.Id) || IsMissingOrPlaceholder(bff.Secret))
			{
				if (externalEnabled)
				{
					throw new InvalidOperationException("External authentication is enabled but BffClient:Id and BffClient:Secret are not configured with non-placeholder values.");
				}

				if (!environment.IsDevelopment())
				{
					throw new InvalidOperationException("BffClient:Id and BffClient:Secret must not be empty or placeholders.");
				}
			}

			if (externalEnabled)
			{
				if (!Uri.TryCreate(bff.CallbackUri, UriKind.Absolute, out var callbackUri)
					|| callbackUri.Scheme != Uri.UriSchemeHttps && !(devOrTest && callbackUri.Scheme == Uri.UriSchemeHttp))
				{
					throw new InvalidOperationException("External authentication requires BffClient:CallbackUri to be an absolute HTTPS URI (HTTP is allowed only in Development/Testing).");
				}

				if (!string.IsNullOrWhiteSpace(bff.ManageUri)
					&& (!Uri.TryCreate(bff.ManageUri, UriKind.Absolute, out var manageUri)
						|| manageUri.Scheme != Uri.UriSchemeHttps && !(devOrTest && manageUri.Scheme == Uri.UriSchemeHttp)
						|| manageUri.AbsolutePath is "" or "/"))
				{
					throw new InvalidOperationException("BffClient:ManageUri must be an absolute HTTPS URI pointing at a page (HTTP is allowed only in Development/Testing).");
				}
			}
		}
	}
}
