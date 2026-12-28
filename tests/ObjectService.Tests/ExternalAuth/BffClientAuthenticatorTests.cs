using Microsoft.Extensions.Options;
using NUnit.Framework;
using ObjectService.Identity.ExternalAuth;
using System.Text;

namespace Tests.ExternalAuth;

[TestFixture]
public class BffClientAuthenticatorTests
{
	private const string ClientId = "objectservice-web";
	private const string ClientSecret = "bff-secret-value:with-colon";
	private const string CallbackUri = "https://web.example.com/bff/auth/callback";

	private static BffClientAuthenticator Create(BffClientOptions? options = null) =>
		new(Options.Create(options ?? new BffClientOptions { Id = ClientId, Secret = ClientSecret, CallbackUri = CallbackUri }));

	private static string Basic(string id, string secret) =>
		"Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{id}:{secret}"));

	[Test]
	public void IsConfigured_WithValidSettings_IsTrue()
	{
		var authenticator = Create();

		using (Assert.EnterMultipleScope())
		{
			Assert.That(authenticator.IsConfigured, Is.True);
			Assert.That(authenticator.ClientId, Is.EqualTo(ClientId));
			Assert.That(authenticator.CallbackUri, Is.EqualTo(CallbackUri));
			Assert.That(authenticator.ManageUri, Is.EqualTo("https://web.example.com/account/manage"));
		}
	}

	[TestCase("", "secret", CallbackUri)]
	[TestCase("id", "", CallbackUri)]
	[TestCase("placeholder", "secret", CallbackUri)]
	[TestCase("id", "your-secret", CallbackUri)]
	[TestCase("id", "secret", "")]
	[TestCase("id", "secret", "/relative")]
	public void IsConfigured_WithMissingOrPlaceholderSettings_IsFalse(string id, string secret, string callback)
	{
		var authenticator = Create(new BffClientOptions { Id = id, Secret = secret, CallbackUri = callback });

		using (Assert.EnterMultipleScope())
		{
			Assert.That(authenticator.IsConfigured, Is.False);
			Assert.That(authenticator.ManageUri, Is.Empty);
		}
	}

	[Test]
	public void TryAuthenticate_ValidCredentials_Succeeds()
	{
		var authenticator = Create();

		var ok = authenticator.TryAuthenticate(Basic(ClientId, ClientSecret), out var clientId);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ok, Is.True);
			Assert.That(clientId, Is.EqualTo(ClientId));
		}
	}

	[Test]
	public void TryAuthenticate_IsCaseInsensitiveForSchemeAndSplitsOnFirstColon()
	{
		var authenticator = Create();
		var header = "basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));

		var ok = authenticator.TryAuthenticate(header, out var clientId);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ok, Is.True);
			Assert.That(clientId, Is.EqualTo(ClientId));
		}
	}

	[TestCase("wrong-secret")]
	[TestCase("bff-secret-value")]
	[TestCase("bff-secret-value:with-colon-extra")]
	public void TryAuthenticate_WrongSecret_Fails(string wrongSecret)
	{
		var authenticator = Create();

		var ok = authenticator.TryAuthenticate(Basic(ClientId, wrongSecret), out var clientId);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ok, Is.False);
			Assert.That(clientId, Is.Null);
		}
	}

	[Test]
	public void TryAuthenticate_WrongClientId_Fails()
	{
		var authenticator = Create();

		var ok = authenticator.TryAuthenticate(Basic("other-client", ClientSecret), out var clientId);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ok, Is.False);
			Assert.That(clientId, Is.Null);
		}
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("Bearer token")]
	[TestCase("Basic ")]
	[TestCase("Basic not-base64!!!")]
	[TestCase("Basic " + "bm9jb2xvbg==")] // "nocolon"
	public void TryAuthenticate_MalformedHeaders_Fail(string? header)
	{
		var authenticator = Create();

		var ok = authenticator.TryAuthenticate(header, out var clientId);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ok, Is.False);
			Assert.That(clientId, Is.Null);
		}
	}

	[Test]
	public void TryAuthenticate_Unconfigured_FailsEvenWithMatchingCredentials()
	{
		var authenticator = Create(new BffClientOptions { Id = ClientId, Secret = "", CallbackUri = CallbackUri });

		var ok = authenticator.TryAuthenticate(Basic(ClientId, ""), out var clientId);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(ok, Is.False);
			Assert.That(clientId, Is.Null);
		}
	}

	[Test]
	public void ManageUri_UsesExplicitValueWhenConfigured()
	{
		var authenticator = Create(new BffClientOptions
		{
			Id = ClientId,
			Secret = ClientSecret,
			CallbackUri = CallbackUri,
			ManageUri = "https://web.example.com/account",
		});

		Assert.That(authenticator.ManageUri, Is.EqualTo("https://web.example.com/account"));
	}
}
