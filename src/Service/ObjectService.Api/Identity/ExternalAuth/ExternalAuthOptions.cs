namespace ObjectService.Identity.ExternalAuth;

/// <summary>Configuration for the Discord OAuth provider (<c>Discord</c> configuration section).</summary>
public sealed class DiscordProviderOptions
{
	public const string SectionName = "Discord";

	public bool Enabled { get; set; }

	public string ClientId { get; set; } = string.Empty;

	public string ClientSecret { get; set; } = string.Empty;

	/// <summary>Optional endpoint override. Only permitted in Development or Testing.</summary>
	public string? AuthorizationEndpoint { get; set; }

	/// <summary>Optional endpoint override. Only permitted in Development or Testing.</summary>
	public string? TokenEndpoint { get; set; }

	/// <summary>Optional endpoint override. Only permitted in Development or Testing.</summary>
	public string? UserInformationEndpoint { get; set; }
}

/// <summary>Configuration for the confidential Blazor BFF client (<c>BffClient</c> section).</summary>
public sealed class BffClientOptions
{
	public const string SectionName = "BffClient";

	public string Id { get; set; } = string.Empty;

	public string Secret { get; set; } = string.Empty;

	/// <summary>Fixed browser-facing URI the API redirects to after a successful login handoff.</summary>
	public string CallbackUri { get; set; } = string.Empty;

	/// <summary>Browser-facing account management page the API redirects to after account linking.</summary>
	public string? ManageUri { get; set; }

	public string EffectiveManageUri => !string.IsNullOrWhiteSpace(ManageUri)
		? ManageUri!
		: new Uri(new Uri(CallbackUri, UriKind.Absolute), "/account/manage").ToString();
}

/// <summary>Configuration for the external authentication subsystem (<c>ExternalAuth</c> section).</summary>
public sealed class ExternalAuthOptions
{
	public const string SectionName = "ExternalAuth";

	/// <summary>Lifetime of single-use login handoff codes issued by the API.</summary>
	public int HandoffCodeTtlSeconds { get; set; } = 60;

	/// <summary>Lifetime of the short-lived link-start tickets issued by the authenticated link endpoint.</summary>
	public int LinkTicketTtlSeconds { get; set; } = 120;

	public TestProviderOptions TestProvider { get; set; } = new();
}

/// <summary>Configuration for the Development/Testing-only stub OAuth provider.</summary>
public sealed class TestProviderOptions
{
	public bool Enabled { get; set; }

	public List<TestProviderIdentity> Identities { get; set; } = [];
}

public sealed class TestProviderIdentity
{
	public string ProviderKey { get; set; } = string.Empty;
	public string DisplayName { get; set; } = string.Empty;
}
