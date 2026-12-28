using NUnit.Framework;
using ObjectService.Web.Bff;

namespace ObjectService.Web.Tests;

[TestFixture]
public sealed class BffOAuthStateTests
{
	private static readonly DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

	// The cookie transport (Response.Cookies.Append / Request.Cookies) applies Uri.EscapeDataString once.
	private static string EncodeForCookieTransport(BffOAuthState state)
		=> Uri.EscapeDataString(state.Encode());

	[Test]
	public void EncodeAndDecode_RoundTripsState()
	{
		var state = BffOAuthState.Create("discord", "/objects?page=2&filter=bus", Now);

		var decoded = BffOAuthState.TryDecode(EncodeForCookieTransport(state), Now.AddMinutes(1));

		Assert.That(decoded, Is.Not.Null);
		Assert.That(decoded!.Nonce, Is.EqualTo(state.Nonce));
		Assert.That(decoded.Provider, Is.EqualTo("discord"));
		Assert.That(decoded.IssuedAt, Is.EqualTo(Now));
		Assert.That(decoded.ReturnUrl, Is.EqualTo("/objects?page=2&filter=bus"));
	}

	[Test]
	public void NewNonce_GeneratesUniqueUrlSafeValues()
	{
		var first = BffOAuthState.NewNonce();
		var second = BffOAuthState.NewNonce();

		Assert.That(first, Is.Not.EqualTo(second));
		Assert.That(first.Length, Is.GreaterThanOrEqualTo(16));
		Assert.That(first, Does.Match("^[A-Za-z0-9_-]+$"));
	}

	[Test]
	public void TryDecode_RoundTripsWithTheProvidersAddedLater()
	{
		var state = BffOAuthState.Create("test", "/account/manage", Now);

		var decoded = BffOAuthState.TryDecode(EncodeForCookieTransport(state), Now);

		Assert.That(decoded!.Provider, Is.EqualTo("test"));
		Assert.That(decoded.ReturnUrl, Is.EqualTo("/account/manage"));
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("   ")]
	[TestCase("abc")]
	[TestCase("a.b.c")]
	public void TryDecode_RejectsMissingOrMalformedValues(string? value)
	{
		Assert.That(BffOAuthState.TryDecode(value, Now), Is.Null);
	}

	[Test]
	public void TryDecode_RejectsTamperedNonceAndProvider()
	{
		var state = BffOAuthState.Create("discord", "/account/manage", Now);
		var encoded = state.Encode();

		Assert.That(BffOAuthState.TryDecode("short." + encoded.Split('.', 2)[1], Now), Is.Null);
		Assert.That(BffOAuthState.TryDecode(encoded.Replace(state.Nonce, state.Nonce + "!"), Now), Is.Null);
		Assert.That(BffOAuthState.TryDecode(encoded.Replace(".discord.", "..bad."), Now), Is.Null);
	}

	[Test]
	public void TryDecode_RejectsExpiredAndFutureStates()
	{
		var state = EncodeForCookieTransport(BffOAuthState.Create("discord", "/account/manage", Now));

		Assert.That(BffOAuthState.TryDecode(state, Now - TimeSpan.FromMinutes(2)), Is.Null, "Issued too far in the future");
		Assert.That(BffOAuthState.TryDecode(state, Now + BffOAuthState.Lifetime + TimeSpan.FromSeconds(1)), Is.Null, "Expired");
		Assert.That(BffOAuthState.TryDecode(state, Now + BffOAuthState.Lifetime), Is.Not.Null, "At the lifetime boundary");
	}

	[Test]
	public void TryDecode_RejectsUnparseableTimestampAndOutOfRangeSeconds()
	{
		var state = BffOAuthState.Create("discord", "/account/manage", Now);
		var parts = state.Encode().Split('.');

		Assert.That(BffOAuthState.TryDecode(string.Join('.', parts[0], parts[1], "not-a-number", parts[3]), Now), Is.Null);
		Assert.That(BffOAuthState.TryDecode(string.Join('.', parts[0], parts[1], "999999999999999999", parts[3]), Now), Is.Null);
		Assert.That(BffOAuthState.TryDecode(string.Join('.', parts[0], parts[1], parts[2], "%ZZ"), Now)!.ReturnUrl, Is.EqualTo("/account/manage"));
	}

	[TestCase("//evil.example")]
	[TestCase("/\\evil.example")]
	[TestCase("https://evil.example/account")]
	[TestCase("/account\\..\\evil")]
	[TestCase("/account\nfoo")]
	[TestCase("account/manage")]
	[TestCase("")]
	public void TryDecode_FallsBackToManageForNonLocalReturnUrls(string returnUrl)
	{
		var state = BffOAuthState.Create("discord", returnUrl, Now);

		var decoded = BffOAuthState.TryDecode(EncodeForCookieTransport(state), Now);

		Assert.That(decoded!.ReturnUrl, Is.EqualTo("/account/manage"));
	}

	[TestCase("/")]
	[TestCase("/account/manage")]
	[TestCase("/objects?page=2#top")]
	public void IsLocalUrl_AcceptsRootRelativeUrls(string url)
	{
		Assert.That(BffOAuthState.IsLocalUrl(url), Is.True);
	}

	[Test]
	public void IsLocalUrl_RejectsExternalAndProtocolRelativeUrls()
	{
		Assert.That(BffOAuthState.IsLocalUrl("//evil.example"), Is.False);
		Assert.That(BffOAuthState.IsLocalUrl("/\\evil.example"), Is.False);
		Assert.That(BffOAuthState.IsLocalUrl("https://evil.example"), Is.False);
		Assert.That(BffOAuthState.IsLocalUrl(null), Is.False);
		Assert.That(BffOAuthState.IsLocalUrl("/a\\b"), Is.False);
		Assert.That(BffOAuthState.IsLocalUrl("/a\u0000b"), Is.False);
	}

	[TestCase("discord")]
	[TestCase("test")]
	[TestCase("my-provider_1")]
	[TestCase("Google")]
	public void IsValidProvider_AcceptsSafeProviderNames(string provider)
	{
		Assert.That(BffOAuthState.IsValidProvider(provider), Is.True);
	}

	[TestCase(null)]
	[TestCase("")]
	[TestCase("-discord")]
	[TestCase("_discord")]
	[TestCase("discord.io")]
	[TestCase("discord/provider")]
	[TestCase("discord provider")]
	[TestCase("d\u00e9iscord")]
	public void IsValidProvider_RejectsUnsafeProviderNames(string? provider)
	{
		Assert.That(BffOAuthState.IsValidProvider(provider), Is.False);
	}

	[Test]
	public void IsValidProvider_RejectsOverlongProviderNames()
	{
		Assert.That(BffOAuthState.IsValidProvider(new string('a', 50)), Is.True);
		Assert.That(BffOAuthState.IsValidProvider(new string('a', 51)), Is.False);
	}
}
