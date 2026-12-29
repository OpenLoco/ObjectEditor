using Gui.Services;
using NUnit.Framework;
using System;
using System.IO;
using System.Text;

namespace Tests.Account;

[TestFixture]
public class ProtectedSessionStoreTests
{
	static string TempFile() => Path.Combine(Path.GetTempPath(), $"objecteditor-session-{Guid.NewGuid():N}.session");

	static StoredAccountSession Session() => new(
		"https://objects.example.test/",
		AccountTestData.User(7, "market_user"),
		"Bearer",
		"secret-access-token-value",
		"secret-refresh-token-value",
		DateTimeOffset.UtcNow.AddMinutes(30));

	[Test]
	public void SaveAndLoad_RoundTripsSession_AndNeverStoresPlaintextTokens()
	{
		var path = TempFile();
		try
		{
			var store = new ProtectedSessionStore(path);
			var original = Session();

			Assert.That(store.Save(original), Is.True);
			Assert.That(File.Exists(path), Is.True);

			var bytes = File.ReadAllBytes(path);
			if (OperatingSystem.IsWindows())
			{
				var raw = Encoding.UTF8.GetString(bytes);
				Assert.That(raw, Does.Not.Contain("secret-access-token-value"));
				Assert.That(raw, Does.Not.Contain("secret-refresh-token-value"));
				Assert.That(raw, Does.Not.Contain("market_user"));
			}

			var loaded = store.Load();
			Assert.That(loaded, Is.Not.Null);
			Assert.That(loaded!.ServerAddress, Is.EqualTo(original.ServerAddress));
			Assert.That(loaded.User.UserName, Is.EqualTo("market_user"));
			Assert.That(loaded.AccessToken, Is.EqualTo("secret-access-token-value"));
			Assert.That(loaded.RefreshToken, Is.EqualTo("secret-refresh-token-value"));

			store.Clear();
			Assert.That(File.Exists(path), Is.False);
			Assert.That(store.Load(), Is.Null);
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}

	[Test]
	public void Load_CorruptFile_ReturnsNullAndRemovesFile()
	{
		var path = TempFile();
		try
		{
			File.WriteAllBytes(path, [0x01, 0x02, 0x03, 0x04, 0x05]);
			var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());

			Assert.That(store.Load(), Is.Null);
			Assert.That(File.Exists(path), Is.False);
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}

	[Test]
	public void Save_UsesInjectedProtector()
	{
		var path = TempFile();
		try
		{
			var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
			Assert.That(store.Save(Session()), Is.True);
			var loaded = store.Load();
			Assert.That(loaded?.User.Id, Is.EqualTo(7UL));
		}
		finally
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}
	}
}
