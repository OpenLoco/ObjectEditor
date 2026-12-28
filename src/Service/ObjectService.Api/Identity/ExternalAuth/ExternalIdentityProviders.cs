using System.Security.Claims;

namespace ObjectService.Identity.ExternalAuth;

internal static class ExternalIdentityReader
{
	private const int MaxProviderKeyLength = 128;
	private const int MaxDisplayNameLength = 100;

	public static ExternalIdentity? Read(string provider, ClaimsPrincipal principal, params string[] keyClaimTypes)
	{
		var key = keyClaimTypes
			.Select(principal.FindFirstValue)
			.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim();
		if (string.IsNullOrEmpty(key) || key.Length > MaxProviderKeyLength)
		{
			return null;
		}

		var display = principal.FindFirstValue(ExternalAuthConstants.DiscordGlobalNameClaimType)
			?? principal.FindFirstValue(ClaimTypes.Name)
			?? principal.FindFirstValue("name")
			?? principal.FindFirstValue("preferred_username");
		if (!string.IsNullOrWhiteSpace(display))
		{
			display = display.Trim();
			if (display.Length > MaxDisplayNameLength)
			{
				display = display[..MaxDisplayNameLength];
			}
		}

		return new ExternalIdentity(provider, key, string.IsNullOrWhiteSpace(display) ? null : display);
	}
}

/// <summary>Identity mapper for Discord (production provider).</summary>
public sealed class DiscordExternalIdentityProvider : IExternalIdentityProvider
{
	public static readonly ExternalAuthProviderDescriptor DefaultDescriptor = new(
		ExternalAuthConstants.LoginProviderDiscord,
		"Discord",
		"Discord",
		$"/v2/identity/external/{ExternalAuthConstants.LoginProviderDiscord}/callback");

	public static DiscordExternalIdentityProvider Instance { get; } = new();

	public ExternalAuthProviderDescriptor Descriptor => DefaultDescriptor;

	public ExternalIdentity? ReadIdentity(ClaimsPrincipal principal) =>
		ExternalIdentityReader.Read(DefaultDescriptor.Key, principal, ClaimTypes.NameIdentifier, "urn:discord:user:id");
}

/// <summary>Identity mapper for the Development/Testing-only stub OAuth provider.</summary>
public sealed class TestExternalIdentityProvider : IExternalIdentityProvider
{
	public static readonly ExternalAuthProviderDescriptor DefaultDescriptor = new(
		ExternalAuthConstants.LoginProviderTest,
		"Test Provider (Development)",
		ExternalAuthConstants.TestProviderScheme,
		$"/v2/identity/external/{ExternalAuthConstants.LoginProviderTest}/callback");

	public static TestExternalIdentityProvider Instance { get; } = new();

	public ExternalAuthProviderDescriptor Descriptor => DefaultDescriptor;

	public ExternalIdentity? ReadIdentity(ClaimsPrincipal principal) =>
		ExternalIdentityReader.Read(DefaultDescriptor.Key, principal, ClaimTypes.NameIdentifier, "id");
}
