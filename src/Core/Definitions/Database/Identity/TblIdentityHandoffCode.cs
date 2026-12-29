namespace Definitions.Database;

/// <summary>
/// A short-lived, single-use OAuth handoff code issued by the API after an external login completes and
/// exchanged server-to-server by the BFF. Only the SHA-256 hash of the code is stored.
/// </summary>
public class TblIdentityHandoffCode
{
	public required string CodeHash { get; set; }
	public UniqueObjectId UserId { get; set; }
	public TblUser? User { get; set; }
	public required string Purpose { get; set; }
	public required string ClientId { get; set; }
	public required string CallbackUri { get; set; }
	public string? CodeChallenge { get; set; }
	public string? CodeChallengeMethod { get; set; }
	public DateTime CreatedAtUtc { get; set; }
	public DateTime ExpiresAtUtc { get; set; }
	public DateTime? ConsumedAtUtc { get; set; }
}
