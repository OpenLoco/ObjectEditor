using Definitions.Database;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;

namespace ObjectService.Identity.ExternalAuth;

public sealed record ConsumedHandoffCode(
	UniqueObjectId UserId,
	string Purpose,
	string ClientId,
	string CallbackUri,
	string? CodeChallenge = null,
	string? CodeChallengeMethod = null);

public interface IHandoffCodeService
{
	Task<string> IssueAsync(UniqueObjectId userId, string purpose, string clientId, string callbackUri, CancellationToken cancellationToken, string? codeChallenge = null, string? codeChallengeMethod = null);

	Task<ConsumedHandoffCode?> ConsumeAsync(string code, string purpose, string clientId, CancellationToken cancellationToken);

	Task PurgeExpiredAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Issues and atomically consumes the short-lived, single-use codes that hand an authenticated API
/// user to the BFF. Only the SHA-256 hash of each code is persisted.
/// </summary>
public sealed class HandoffCodeService(LocoDbContext db, IOptions<ExternalAuthOptions> options, TimeProvider timeProvider) : IHandoffCodeService
{
	private readonly ExternalAuthOptions _options = options.Value;

	public async Task<string> IssueAsync(
		UniqueObjectId userId,
		string purpose,
		string clientId,
		string callbackUri,
		CancellationToken cancellationToken,
		string? codeChallenge = null,
		string? codeChallengeMethod = null)
	{
		var now = timeProvider.GetUtcNow().UtcDateTime;
		var ttlSeconds = string.Equals(purpose, ExternalAuthConstants.LinkTicketPurpose, StringComparison.Ordinal)
			? _options.LinkTicketTtlSeconds
			: _options.HandoffCodeTtlSeconds;
		var code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

		db.IdentityHandoffCodes.Add(new TblIdentityHandoffCode
		{
			CodeHash = HashCode(code),
			UserId = userId,
			Purpose = purpose,
			ClientId = clientId,
			CallbackUri = callbackUri,
			CodeChallenge = codeChallenge,
			CodeChallengeMethod = codeChallengeMethod,
			CreatedAtUtc = now,
			ExpiresAtUtc = now.AddSeconds(ttlSeconds),
		});
		await db.SaveChangesAsync(cancellationToken);

		await TryPurgeExpiredAsync(cancellationToken);
		return code;
	}

	public async Task<ConsumedHandoffCode?> ConsumeAsync(string code, string purpose, string clientId, CancellationToken cancellationToken)
	{
		if (string.IsNullOrWhiteSpace(code) || code.Length > 256)
		{
			return null;
		}

		var hash = HashCode(code);
		var now = timeProvider.GetUtcNow().UtcDateTime;

		// A single conditional UPDATE guarantees at-most-once consumption even under concurrent exchange attempts.
		var affected = await db.IdentityHandoffCodes
			.Where(c => c.CodeHash == hash
				&& c.Purpose == purpose
				&& c.ClientId == clientId
				&& c.ConsumedAtUtc == null
				&& c.ExpiresAtUtc > now)
			.ExecuteUpdateAsync(setters => setters.SetProperty(c => c.ConsumedAtUtc, now), cancellationToken);
		if (affected != 1)
		{
			return null;
		}

		return await db.IdentityHandoffCodes
			.AsNoTracking()
			.Where(c => c.CodeHash == hash)
			.Select(c => new ConsumedHandoffCode(c.UserId, c.Purpose, c.ClientId, c.CallbackUri, c.CodeChallenge, c.CodeChallengeMethod))
			.SingleOrDefaultAsync(cancellationToken);
	}

	public Task PurgeExpiredAsync(CancellationToken cancellationToken)
	{
		var cutoff = timeProvider.GetUtcNow().UtcDateTime.AddHours(-1);
		return db.IdentityHandoffCodes
			.Where(c => c.ExpiresAtUtc < cutoff || (c.ConsumedAtUtc != null && c.ConsumedAtUtc < cutoff))
			.ExecuteDeleteAsync(cancellationToken);
	}

	private async Task TryPurgeExpiredAsync(CancellationToken cancellationToken)
	{
		try
		{
			await PurgeExpiredAsync(cancellationToken);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			// Cleanup is best-effort; the code has already been persisted.
		}
	}

	private static string HashCode(string code) =>
		Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
