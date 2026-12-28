using System.Globalization;
using System.Security.Cryptography;

namespace ObjectService.Web.Bff;

/// <summary>
/// Encodes and validates the browser-bound OAuth state cookie used between the BFF start endpoint and
/// the callback. The provider redirect does not echo a state parameter, so this single-use HttpOnly
/// cookie is what binds the authorization response to the browser that initiated the request.
/// </summary>
public sealed record BffOAuthState(string Nonce, string Provider, DateTimeOffset IssuedAt, string ReturnUrl)
{
	public const string CookieName = "objectservice.oauth.state";
	public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

	public static string NewNonce()
		=> Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
			.TrimEnd('=')
			.Replace('+', '-')
			.Replace('/', '_');

	public static BffOAuthState Create(string provider, string returnUrl, DateTimeOffset nowUtc)
		=> new(NewNonce(), provider, nowUtc, returnUrl);

	/// <summary>
	/// Encodes the state for the cookie value. The cookie transport applies <see cref="Uri.EscapeDataString"/>
	/// once when writing the Set-Cookie header, which <see cref="TryDecode"/> reverses once when reading.
	/// </summary>
	public string Encode()
		=> string.Join(
			'.',
			Nonce,
			Provider,
			IssuedAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture),
			ReturnUrl);

	public static BffOAuthState? TryDecode(string? value, DateTimeOffset nowUtc)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		var parts = value.Split('.', 4);
		if (parts.Length != 4)
		{
			return null;
		}

		var nonce = parts[0];
		var provider = parts[1];
		if (nonce.Length is < 16 or > 128 || !IsBase64Url(nonce) || !IsValidProvider(provider))
		{
			return null;
		}

		if (!long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var unixSeconds))
		{
			return null;
		}

		DateTimeOffset issuedAt;
		try
		{
			issuedAt = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
		}
		catch (ArgumentOutOfRangeException)
		{
			return null;
		}

		if (issuedAt > nowUtc.AddMinutes(1) || nowUtc - issuedAt > Lifetime)
		{
			return null;
		}

		string returnUrl;
		try
		{
			returnUrl = Uri.UnescapeDataString(parts[3]);
		}
		catch (UriFormatException)
		{
			return null;
		}

		return new BffOAuthState(nonce, provider, issuedAt, IsLocalUrl(returnUrl) ? returnUrl : "/account/manage");
	}

	public static bool IsValidProvider(string? provider)
	{
		if (string.IsNullOrEmpty(provider) || provider.Length > 50 || !char.IsAsciiLetterOrDigit(provider[0]))
		{
			return false;
		}

		foreach (var c in provider)
		{
			if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
			{
				return false;
			}
		}

		return true;
	}

	public static bool IsLocalUrl(string? url)
		=> !string.IsNullOrEmpty(url)
			&& url[0] == '/'
			&& (url.Length == 1 || (url[1] != '/' && url[1] != '\\'))
			&& !url.Contains('\\')
			&& !url.Any(char.IsControl);

	private static bool IsBase64Url(string value)
	{
		foreach (var c in value)
		{
			if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
			{
				return false;
			}
		}

		return true;
	}
}