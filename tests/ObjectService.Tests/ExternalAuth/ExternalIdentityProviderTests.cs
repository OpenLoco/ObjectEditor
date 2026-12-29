using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;
using System.Security.Claims;

namespace Tests.ExternalAuth;

[TestFixture]
public class ExternalIdentityProviderTests
{
	private static ClaimsPrincipal Principal(params (string Type, string Value)[] claims)
	{
		var identity = new ClaimsIdentity(claims.Select(c => new Claim(c.Type, c.Value)), "Test");
		return new ClaimsPrincipal(identity);
	}

	[Test]
	public void Discord_ReadsStableIdAndPrefersGlobalName()
	{
		var principal = Principal(
			(ClaimTypes.NameIdentifier, "1234567890"),
			(ClaimTypes.Name, "username"),
			(ExternalAuthConstants.DiscordGlobalNameClaimType, "  Display Name  "));

		var identity = DiscordExternalIdentityProvider.Instance.ReadIdentity(principal);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(identity, Is.Not.Null);
			Assert.That(identity!.Provider, Is.EqualTo("discord"));
			Assert.That(identity.ProviderKey, Is.EqualTo("1234567890"));
			Assert.That(identity.DisplayName, Is.EqualTo("Display Name"));
		}
	}

	[TestCase("name", "profile-name")]
	[TestCase("preferred_username", "preferred")]
	public void IdentityReader_FallsBackToOtherDisplayNameClaims(string claimType, string expected)
	{
		var principal = Principal((ClaimTypes.NameIdentifier, "id-1"), (claimType, expected));

		var identity = TestExternalIdentityProvider.Instance.ReadIdentity(principal);

		Assert.That(identity!.DisplayName, Is.EqualTo(expected));
	}

	[Test]
	public void Discord_ReadsAlternateIdClaimAndFallsBackToName()
	{
		var principal = Principal(
			("urn:discord:user:id", "abc"),
			(ClaimTypes.Name, "discord-user"));

		var identity = DiscordExternalIdentityProvider.Instance.ReadIdentity(principal);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(identity!.ProviderKey, Is.EqualTo("abc"));
			Assert.That(identity.DisplayName, Is.EqualTo("discord-user"));
		}
	}

	[Test]
	public void ReadIdentity_MissingKey_ReturnsNull()
	{
		var principal = Principal((ClaimTypes.Name, "only-a-name"));

		Assert.That(TestExternalIdentityProvider.Instance.ReadIdentity(principal), Is.Null);
	}

	[Test]
	public void ReadIdentity_WhitespaceKey_ReturnsNull()
	{
		var principal = Principal((ClaimTypes.NameIdentifier, "   "));

		Assert.That(TestExternalIdentityProvider.Instance.ReadIdentity(principal), Is.Null);
	}

	[Test]
	public void ReadIdentity_OversizedKey_ReturnsNull()
	{
		var principal = Principal((ClaimTypes.NameIdentifier, new string('x', 129)));

		Assert.That(TestExternalIdentityProvider.Instance.ReadIdentity(principal), Is.Null);
	}

	[Test]
	public void ReadIdentity_DisplayNameIsTruncatedTo100Chars()
	{
		var principal = Principal((ClaimTypes.NameIdentifier, "id"), (ClaimTypes.Name, new string('n', 150)));

		var identity = TestExternalIdentityProvider.Instance.ReadIdentity(principal);

		Assert.That(identity!.DisplayName, Has.Length.EqualTo(100));
	}

	[Test]
	public void ReadIdentity_NoDisplayName_ReturnsNullDisplay()
	{
		var principal = Principal((ClaimTypes.NameIdentifier, "id"));

		var identity = TestExternalIdentityProvider.Instance.ReadIdentity(principal);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(identity!.ProviderKey, Is.EqualTo("id"));
			Assert.That(identity.DisplayName, Is.Null);
		}
	}

	[Test]
	public void Registry_OrdersProvidersAndLooksUpCaseInsensitively()
	{
		var registry = new ExternalAuthProviderRegistry([TestExternalIdentityProvider.Instance, DiscordExternalIdentityProvider.Instance]);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(registry.Providers.Select(p => p.Key), Is.EqualTo(new[] { "discord", "test" }));
			Assert.That(registry.Find("DISCORD")?.DisplayName, Is.EqualTo("Discord"));
			Assert.That(registry.Find("missing"), Is.Null);
			Assert.That(registry.FindIdentityProvider("test"), Is.SameAs(TestExternalIdentityProvider.Instance));
			Assert.That(registry.FindByScheme("TestProvider"), Is.SameAs(TestExternalIdentityProvider.Instance));
			Assert.That(registry.FindByScheme("Discord"), Is.SameAs(DiscordExternalIdentityProvider.Instance));
			Assert.That(registry.FindByScheme("Unknown"), Is.Null);
		}
	}

	[Test]
	public void ProviderDescriptors_UseDedicatedCallbackPaths()
	{
		using (Assert.EnterMultipleScope())
		{
			Assert.That(DiscordExternalIdentityProvider.Instance.Descriptor.CallbackPath, Is.EqualTo("/v2/identity/external/discord/callback"));
			Assert.That(TestExternalIdentityProvider.Instance.Descriptor.CallbackPath, Is.EqualTo("/v2/identity/external/test/callback"));
		}
	}
}
