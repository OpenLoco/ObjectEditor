using System.Security.Claims;

namespace ObjectService.Identity.ExternalAuth;

/// <summary>Constants shared by the external authentication flows.</summary>
public static class ExternalAuthConstants
{
	public const string PurposeItem = "objectservice.purpose";
	public const string UserIdItem = "objectservice.userId";
	public const string LoginFlow = "login";
	public const string LinkFlow = "link";
	public const string LinkTicketPurpose = "link";
	public const string ErrorQueryKey = "error";
	public const string LinkErrorQueryKey = "linkError";
	public const string LinkedQueryKey = "linked";
	public const string LoginProviderDiscord = "discord";
	public const string LoginProviderTest = "test";
	public const string TestProviderScheme = "TestProvider";
	public const string TestProviderClientId = "objectservice-test-provider";
	public const string TestProviderClientSecret = "objectservice-test-provider-secret";
	public const string DiscordGlobalNameClaimType = "urn:discord:user:global_name";

	// Native/desktop public PKCE sign-in flow. The flow parameters are carried through the OAuth
	// round-trip in the provider-protected AuthenticationProperties.
	public const string FlowModeItem = "objectservice.flowMode";
	public const string NativeFlow = "native";
	public const string RedirectUriItem = "objectservice.redirectUri";
	public const string CodeChallengeItem = "objectservice.codeChallenge";
	public const string CodeChallengeMethodItem = "objectservice.codeChallengeMethod";
	public const string NativeStateItem = "objectservice.nativeState";
	public const string NativeLoginPurpose = "native-login";
	public const string NativeClientId = "desktop-native";
}

/// <summary>Provider-neutral description of a configured external sign-in provider.</summary>
public sealed record ExternalAuthProviderDescriptor(string Key, string DisplayName, string Scheme, string CallbackPath);

/// <summary>The minimal, provider-neutral identity extracted from a provider's profile.</summary>
public sealed record ExternalIdentity(string Provider, string ProviderKey, string? DisplayName);

/// <summary>Maps a provider's authenticated principal to a provider-neutral identity.</summary>
public interface IExternalIdentityProvider
{
	ExternalAuthProviderDescriptor Descriptor { get; }

	ExternalIdentity? ReadIdentity(ClaimsPrincipal principal);
}

/// <summary>Lookup for the configured external sign-in providers.</summary>
public interface IExternalAuthProviderRegistry
{
	IReadOnlyList<ExternalAuthProviderDescriptor> Providers { get; }

	ExternalAuthProviderDescriptor? Find(string providerKey);

	IExternalIdentityProvider? FindIdentityProvider(string providerKey);

	IExternalIdentityProvider? FindByScheme(string scheme);
}
