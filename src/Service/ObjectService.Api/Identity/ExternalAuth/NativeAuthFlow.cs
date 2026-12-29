using Microsoft.AspNetCore.WebUtilities;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace ObjectService.Identity.ExternalAuth;

/// <summary>
/// Validation and PKCE helpers for the public desktop/native sign-in flow (RFC 8252 loopback
/// redirect plus RFC 7636 S256 PKCE). No client secret is involved: the desktop exchanges the
/// single-use code directly with its code verifier.
/// </summary>
public static class NativeAuthFlow
{
	public const string PkceMethodS256 = "S256";
	public const int MinVerifierLength = 43;
	public const int MaxVerifierLength = 128;
	public const int MaxStateLength = 256;
	public const int MaxRedirectUriLength = 512;

	public static bool IsNativeChallenge(string? redirectUri, string? codeChallenge, string? codeChallengeMethod, string? state)
		=> !string.IsNullOrEmpty(redirectUri)
			|| !string.IsNullOrEmpty(codeChallenge)
			|| !string.IsNullOrEmpty(codeChallengeMethod)
			|| !string.IsNullOrEmpty(state);

	/// <summary>
	/// Only an absolute <c>http://127.0.0.1:port/...</c> or <c>http://[::1]:port/...</c> redirect is
	/// accepted. Query strings, fragments and user info are rejected so no extra URL parameters can be
	/// smuggled into the callback.
	/// </summary>
	public static bool IsValidLoopbackRedirectUri(string? value, out Uri? uri)
	{
		uri = null;
		if (string.IsNullOrWhiteSpace(value) || value.Length > MaxRedirectUriLength)
		{
			return false;
		}

		if (!Uri.TryCreate(value, UriKind.Absolute, out var parsed)
			|| !string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
			|| !string.IsNullOrEmpty(parsed.UserInfo)
			|| !string.IsNullOrEmpty(parsed.Fragment)
			|| !string.IsNullOrEmpty(parsed.Query)
			|| parsed.Port <= 0)
		{
			return false;
		}

		var host = parsed.Host.Trim('[', ']');
		if (!IPAddress.TryParse(host, out var address) || !IPAddress.IsLoopback(address))
		{
			return false;
		}

		uri = parsed;
		return true;
	}

	public static bool IsValidPkceChallenge(string? challenge)
		=> !string.IsNullOrEmpty(challenge)
			&& challenge.Length is >= MinVerifierLength and <= MaxVerifierLength
			&& challenge.All(c => IsAsciiLetterOrDigit(c) || c is '-' or '_');

	public static bool IsValidPkceVerifier(string? verifier)
		=> !string.IsNullOrEmpty(verifier)
			&& verifier.Length is >= MinVerifierLength and <= MaxVerifierLength
			&& verifier.All(c => IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '~');

	public static bool IsValidState(string? state)
		=> !string.IsNullOrWhiteSpace(state)
			&& state.Length <= MaxStateLength
			&& state.All(c => !char.IsControl(c));

	public static string ComputeCodeChallenge(string verifier)
		=> WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.UTF8.GetBytes(verifier)));

	public static bool FixedTimeEquals(string left, string right)
	{
		var leftBytes = Encoding.UTF8.GetBytes(left);
		var rightBytes = Encoding.UTF8.GetBytes(right);
		return leftBytes.Length == rightBytes.Length
			&& CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
	}

	private static bool IsAsciiLetterOrDigit(char c)
		=> c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9';
}
