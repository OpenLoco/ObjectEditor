using Definitions.Database;
using Microsoft.AspNetCore.Identity;
using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;

namespace Tests.ExternalAuth;

[TestFixture]
public class ExternalLoginServiceTests
{
	[Test]
	public async Task FindOrProvision_CreatesMinimalUserWithOnlyProviderKey()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "test-user-1", "Test User One"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Succeeded, Is.True);
			Assert.That(result.User, Is.Not.Null);
			Assert.That(result.User!.Email, Is.Null);
			Assert.That(result.User.EmailConfirmed, Is.False);
			Assert.That(result.User.UserName, Is.EqualTo("Test_User_One"));
		}

		var logins = await host.UserManager.GetLoginsAsync(result.User!);
		Assert.That(logins.Single().LoginProvider, Is.EqualTo(ExternalAuthConstants.LoginProviderTest));
		Assert.That(logins.Single().ProviderKey, Is.EqualTo("test-user-1"));
	}

	[Test]
	public async Task FindOrProvision_SecondLogin_ReturnsSameUser()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var identity = new ExternalIdentity("test", "test-user-1", "Test User One");

		var first = await host.LoginService.FindOrProvisionUserAsync(identity);
		var second = await host.LoginService.FindOrProvisionUserAsync(identity);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(second.Succeeded, Is.True);
			Assert.That(second.User!.Id, Is.EqualTo(first.User!.Id));
			Assert.That(await host.UserManager.GetLoginsAsync(second.User!), Has.Count.EqualTo(1));
		}
	}

	[Test]
	public async Task FindOrProvision_WhenProvisioningDisabled_RejectsUnknownIdentityWithoutCreatingUser()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.FindOrProvisionUserAsync(
			new ExternalIdentity("test", "test-user-1", "Test User One"),
			allowProvisioning: false);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Succeeded, Is.False);
			Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.ProvisioningDisabled));
			Assert.That(host.UserManager.Users.Count(), Is.EqualTo(0));
		}
	}

	[Test]
	public async Task FindOrProvision_WhenProvisioningDisabled_StillReturnsAlreadyLinkedUser()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var identity = new ExternalIdentity("test", "test-user-1", "Test User One");
		var first = await host.LoginService.FindOrProvisionUserAsync(identity);
		Assert.That(first.Succeeded, Is.True);

		var second = await host.LoginService.FindOrProvisionUserAsync(identity, allowProvisioning: false);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(second.Succeeded, Is.True);
			Assert.That(second.User, Is.Not.Null);
			Assert.That(second.User!.Id, Is.EqualTo(first.User!.Id));
			Assert.That(host.UserManager.Users.Count(), Is.EqualTo(1));
		}
	}

	[TestCase("", "key")]
	[TestCase("test", "")]
	[TestCase("test", "   ")]
	public async Task FindOrProvision_InvalidIdentity_IsRejected(string provider, string key)
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity(provider, key, "Name"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.InvalidIdentity));
			Assert.That(host.Db.Users.Count(), Is.Zero);
		}
	}

	[Test]
	public async Task FindOrProvision_OversizedProviderKey_IsRejected()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", new string('x', 129), "Name"));

		Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.InvalidIdentity));
	}

	[TestCase("  Al!ce@#  ", "Al_ce")]
	[TestCase("a.b-c_d", "a.b-c_d")]
	[TestCase("___", "test_fallback")]
	[TestCase("ab", "test_fallback")]
	[TestCase("", "test_fallback")]
	[TestCase(null, "test_fallback")]
	public async Task FindOrProvision_SanitizesDisplayNameOrFallsBackToProviderKey(string? displayName, string expectedUserName)
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "fallback", displayName));

		Assert.That(result.User!.UserName, Is.EqualTo(expectedUserName));
	}

	[Test]
	public async Task FindOrProvision_LongDisplayName_IsTruncatedToMaxLength()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "k", new string('a', 80)));

		Assert.That(result.User!.UserName, Has.Length.LessThanOrEqualTo(32));
		Assert.That(result.User.UserName, Is.EqualTo(new string('a', 32)));
	}

	[Test]
	public async Task FindOrProvision_UserNameCollision_GeneratesDistinctName()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		_ = await host.CreateLocalUserAsync("Alice");

		var first = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "key-1", "Alice"));
		var second = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "key-2", "Alice"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(first.User!.UserName, Is.Not.EqualTo("Alice"));
			Assert.That(first.User.UserName, Does.StartWith("Alice_"));
			Assert.That(first.User.UserName, Has.Length.LessThanOrEqualTo(32));
			Assert.That(second.User!.UserName, Is.Not.EqualTo(first.User.UserName));
			Assert.That(second.User.UserName, Does.StartWith("Alice_"));
		}
	}

	[Test]
	public async Task FindOrProvision_NeverMatchesExistingLocalAccountByUserNameOrEmail()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var local = await host.CreateLocalUserAsync("alice", "alice@example.com");

		var result = await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "alice@example.com", "alice@example.com"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Succeeded, Is.True);
			Assert.That(result.User!.Id, Is.Not.EqualTo(local.Id));
			Assert.That(result.User.Email, Is.Null);
			Assert.That(await host.UserManager.GetLoginsAsync(local), Is.Empty);
		}
	}

	[Test]
	public async Task Link_ToLocalAccount_AddsLoginAndAllowsUnlink()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var local = await host.CreateLocalUserAsync("localuser");

		var result = await host.LoginService.LinkAsync(local.Id, new ExternalIdentity("test", "test-user-1", "Test User One"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Succeeded, Is.True);
			var logins = await host.UserManager.GetLoginsAsync(local);
			Assert.That(logins.Single().ProviderKey, Is.EqualTo("test-user-1"));

			var providers = await host.LoginService.GetProvidersAsync(local.Id);
			Assert.That(providers.HasLocalPassword, Is.True);
			var test = providers.Providers.Single(p => p.Provider == "test");
			Assert.That(test.IsLinked, Is.True);
			Assert.That(test.CanUnlink, Is.True);
			var discord = providers.Providers.Single(p => p.Provider == "discord");
			Assert.That(discord.IsLinked, Is.False);
			Assert.That(discord.CanUnlink, Is.False);
		}
	}

	[Test]
	public async Task Link_IdentityAlreadyOwnedBySameUser_ReturnsAlreadyLinked()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var local = await host.CreateLocalUserAsync("localuser");
		var identity = new ExternalIdentity("test", "test-user-1", "Test User One");
		_ = await host.LoginService.LinkAsync(local.Id, identity);

		var second = await host.LoginService.LinkAsync(local.Id, identity);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(second.Outcome, Is.EqualTo(ExternalLoginOutcome.AlreadyLinked));
			Assert.That(second.User?.Id, Is.EqualTo(local.Id));
		}
	}

	[Test]
	public async Task Link_IdentityAlreadyOwnedByAnotherUser_ReturnsAlreadyLinkedWithoutLeakingOwner()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var first = await host.CreateLocalUserAsync("firstuser");
		var second = await host.CreateLocalUserAsync("seconduser");
		var identity = new ExternalIdentity("test", "shared-key", "Shared");
		_ = await host.LoginService.LinkAsync(first.Id, identity);

		var result = await host.LoginService.LinkAsync(second.Id, identity);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.AlreadyLinked));
			Assert.That(result.User, Is.Null);
			Assert.That(await host.UserManager.GetLoginsAsync(second), Is.Empty);
		}
	}

	[Test]
	public async Task Link_UserAlreadyHasProvider_ReturnsAlreadyLinked()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var local = await host.CreateLocalUserAsync("localuser");
		_ = await host.LoginService.LinkAsync(local.Id, new ExternalIdentity("test", "key-1", "One"));

		var result = await host.LoginService.LinkAsync(local.Id, new ExternalIdentity("test", "key-2", "Two"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.AlreadyLinked));
			Assert.That(result.User?.Id, Is.EqualTo(local.Id));
			Assert.That(await host.UserManager.GetLoginsAsync(local), Has.Count.EqualTo(1));
		}
	}

	[Test]
	public async Task Link_UnknownUser_ReturnsNotFound()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.LinkAsync(999, new ExternalIdentity("test", "k", "Name"));

		Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.NotFound));
	}

	[Test]
	public async Task Link_InvalidIdentity_IsRejected()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var local = await host.CreateLocalUserAsync("localuser");

		var result = await host.LoginService.LinkAsync(local.Id, new ExternalIdentity("test", "", "Name"));

		Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.InvalidIdentity));
	}

	[Test]
	public async Task Unlink_OnlyRemainingSignInMethod_IsRejected()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var user = (await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "test-user-1", "Test User One"))).User!;

		var result = await host.LoginService.UnlinkAsync(user.Id, "test");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.LastSignInMethod));
			Assert.That(await host.UserManager.GetLoginsAsync(user), Has.Count.EqualTo(1));
		}
	}

	[Test]
	public async Task Unlink_OtherExternalLoginRemains_Succeeds()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var user = (await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "test-user-1", "Test User One"))).User!;
		_ = await host.LoginService.LinkAsync(user.Id, new ExternalIdentity("discord", "discord-1", "Discord User"));

		var result = await host.LoginService.UnlinkAsync(user.Id, "test");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Succeeded, Is.True);
			var logins = await host.UserManager.GetLoginsAsync(user);
			Assert.That(logins.Single().LoginProvider, Is.EqualTo(ExternalAuthConstants.LoginProviderDiscord));

			var last = await host.LoginService.UnlinkAsync(user.Id, "discord");
			Assert.That(last.Outcome, Is.EqualTo(ExternalLoginOutcome.LastSignInMethod));
		}
	}

	[Test]
	public async Task Unlink_LocalPasswordRemains_Succeeds()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var user = await host.CreateLocalUserAsync("localuser");
		_ = await host.LoginService.LinkAsync(user.Id, new ExternalIdentity("test", "k", "Name"));

		var result = await host.LoginService.UnlinkAsync(user.Id, "test");

		using (Assert.EnterMultipleScope())
		{
			Assert.That(result.Succeeded, Is.True);
			Assert.That(await host.UserManager.GetLoginsAsync(user), Is.Empty);
			Assert.That(await host.UserManager.HasPasswordAsync(user), Is.True);
		}
	}

	[Test]
	public async Task Unlink_WhenNotLinked_ReturnsNotFound()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var user = await host.CreateLocalUserAsync("localuser");

		var result = await host.LoginService.UnlinkAsync(user.Id, "test");

		Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.NotFound));
	}

	[Test]
	public async Task Unlink_UnknownUser_ReturnsNotFound()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var result = await host.LoginService.UnlinkAsync(999, "test");

		Assert.That(result.Outcome, Is.EqualTo(ExternalLoginOutcome.NotFound));
	}

	[Test]
	public async Task GetProviders_ForProvisionedUser_OnlyUnlinkableWhenAnotherMethodExists()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();
		var user = (await host.LoginService.FindOrProvisionUserAsync(new ExternalIdentity("test", "test-user-1", "Test User One"))).User!;

		var providers = await host.LoginService.GetProvidersAsync(user.Id);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(providers.HasLocalPassword, Is.False);
			Assert.That(providers.Providers.Select(p => p.Provider), Is.EqualTo(new[] { "discord", "test" }));
			var test = providers.Providers.Single(p => p.Provider == "test");
			Assert.That(test.IsLinked, Is.True);
			Assert.That(test.CanUnlink, Is.False);
			var discord = providers.Providers.Single(p => p.Provider == "discord");
			Assert.That(discord.DisplayName, Is.EqualTo("Discord"));
			Assert.That(discord.IsLinked, Is.False);
		}
	}

	[Test]
	public async Task GetProviders_UnknownUser_ReturnsEmpty()
	{
		using var host = await ExternalAuthTestHost.CreateAsync();

		var providers = await host.LoginService.GetProvidersAsync(999);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(providers.Providers, Is.Empty);
			Assert.That(providers.HasLocalPassword, Is.False);
		}
	}
}
