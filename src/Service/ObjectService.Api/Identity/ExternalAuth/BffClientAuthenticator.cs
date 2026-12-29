using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace ObjectService.Identity.ExternalAuth;

/// <summary>Authenticates the confidential BFF client that exchanges sign-in handoff codes.</summary>
public interface IBffClientAuthenticator
{
	bool IsConfigured { get; }

	string ClientId { get; }

	string CallbackUri { get; }

	string ManageUri { get; }

	bool TryAuthenticate(string? authorizationHeader, out string? clientId);
}

public sealed class BffClientAuthenticator : IBffClientAuthenticator
{
	private readonly BffClientOptions _options;

	public BffClientAuthenticator(IOptions<BffClientOptions> options)
	{
		_options = options.Value;
		IsConfigured = !ExternalAuthConfiguration.IsMissingOrPlaceholder(_options.Id)
			&& !ExternalAuthConfiguration.IsMissingOrPlaceholder(_options.Secret)
			&& Uri.TryCreate(_options.CallbackUri, UriKind.Absolute, out _);
	}

	public bool IsConfigured { get; }

	public string ClientId => _options.Id;

	public string CallbackUri => _options.CallbackUri;

	public string ManageUri => IsConfigured ? _options.EffectiveManageUri : string.Empty;

	public bool TryAuthenticate(string? authorizationHeader, out string? clientId)
	{
		clientId = null;
		if (!IsConfigured || string.IsNullOrWhiteSpace(authorizationHeader))
		{
			return false;
		}

		const string prefix = "Basic ";
		if (!authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		string decoded;
		try
		{
			decoded = Encoding.UTF8.GetString(Convert.FromBase64String(authorizationHeader[prefix.Length..].Trim()));
		}
		catch (FormatException)
		{
			return false;
		}

		var separator = decoded.IndexOf(':');
		if (separator < 0)
		{
			return false;
		}

		var id = decoded[..separator];
		var secret = decoded[(separator + 1)..];
		if (!FixedTimeEquals(id, _options.Id) || !FixedTimeEquals(secret, _options.Secret))
		{
			return false;
		}

		clientId = _options.Id;
		return true;
	}

	// Hash both sides so the comparison is constant-time regardless of the input length.
	private static bool FixedTimeEquals(string left, string right) =>
		CryptographicOperations.FixedTimeEquals(
			SHA256.HashData(Encoding.UTF8.GetBytes(left)),
			SHA256.HashData(Encoding.UTF8.GetBytes(right)));
}
