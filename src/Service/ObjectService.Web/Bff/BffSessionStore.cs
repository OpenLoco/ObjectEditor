using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Definitions.DTO.Identity;

namespace ObjectService.Web.Bff;

/// <summary>In-memory store of BFF sessions keyed by an unguessable session id.</summary>
public sealed class BffSessionStore
{
	private readonly ConcurrentDictionary<string, BffSession> sessions = new(StringComparer.Ordinal);

	public int Count => sessions.Count;

	public BffSession Create(DtoCurrentUser user, TokenResponse token)
	{
		var now = DateTimeOffset.UtcNow;
		var session = new BffSession(
			NewSessionId(),
			user,
			token.AccessToken,
			token.RefreshToken,
			now.AddSeconds(token.ExpiresIn <= 0 ? 3600 : token.ExpiresIn),
			now.Add(BffAuthenticationDefaults.SessionLifetime));
		sessions[session.Id] = session;
		return session;
	}

	public bool TryGet(string id, [NotNullWhen(true)] out BffSession? session)
	{
		if (!sessions.TryGetValue(id, out session))
		{
			return false;
		}

		if (session.ExpiresAt <= DateTimeOffset.UtcNow)
		{
			sessions.TryRemove(id, out _);
			session = null;
			return false;
		}

		return true;
	}

	public void Remove(string id) => sessions.TryRemove(id, out _);

	public static string NewSessionId()
	{
		var bytes = RandomNumberGenerator.GetBytes(32);
		return Convert.ToBase64String(bytes)
			.TrimEnd('=')
			.Replace('+', '-')
			.Replace('/', '_');
	}
}