using Definitions.Database;
using Definitions.DTO.Identity;
using Microsoft.AspNetCore.Identity;
using System.Security.Cryptography;

namespace ObjectService.Identity.ExternalAuth;

public enum ExternalLoginOutcome
{
	Success,
	InvalidIdentity,
	AlreadyLinked,
	LastSignInMethod,
	NotFound,

	/// <summary>The identity has no linked account and provisioning is disabled (e.g. read-only mode).</summary>
	ProvisioningDisabled,
	Failed,
}

public sealed record ExternalLoginResult(ExternalLoginOutcome Outcome, TblUser? User = null)
{
	public bool Succeeded => Outcome == ExternalLoginOutcome.Success;

	public static ExternalLoginResult Ok(TblUser user) => new(ExternalLoginOutcome.Success, user);

	public static ExternalLoginResult Fail(ExternalLoginOutcome outcome, TblUser? user = null) => new(outcome, user);
}

/// <summary>
/// Provider-agnostic Identity rules for external sign-in: find-or-provision by provider key, explicit
/// account linking and unlinking with a last-sign-in-method guard. No email or username matching is
/// ever performed; only the provider's stable key is trusted.
/// </summary>
public interface IExternalLoginService
{
	/// <summary>
	/// Finds the user linked to the external identity, creating one when
	/// <paramref name="allowProvisioning"/> is true. When provisioning is disabled (for example while
	/// the frontend is read-only) an unknown identity fails with
	/// <see cref="ExternalLoginOutcome.ProvisioningDisabled"/> and already-linked users still sign in.
	/// </summary>
	Task<ExternalLoginResult> FindOrProvisionUserAsync(ExternalIdentity identity, bool allowProvisioning = true, CancellationToken ct = default);

	Task<ExternalLoginResult> LinkAsync(UniqueObjectId userId, ExternalIdentity identity, CancellationToken ct = default);

	Task<ExternalLoginResult> UnlinkAsync(UniqueObjectId userId, string providerKey, CancellationToken ct = default);

	Task<DtoAccountProviders> GetProvidersAsync(UniqueObjectId userId, CancellationToken ct = default);
}

public sealed class ExternalLoginService(UserManager<TblUser> userManager, IExternalAuthProviderRegistry providers) : IExternalLoginService
{
	private const int MaxUserNameLength = 32;

	public async Task<ExternalLoginResult> FindOrProvisionUserAsync(ExternalIdentity identity, bool allowProvisioning = true, CancellationToken ct = default)
	{
		if (!IsValid(identity))
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.InvalidIdentity);
		}

		var existing = await userManager.FindByLoginAsync(identity.Provider, identity.ProviderKey);
		if (existing is not null)
		{
			return ExternalLoginResult.Ok(existing);
		}

		if (!allowProvisioning)
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.ProvisioningDisabled);
		}

		// Discord-only users have no email; we never request the email scope or copy provider profile data.
		var user = new TblUser
		{
			UserName = await GenerateUniqueUserNameAsync(identity, ct),
			Email = null,
			EmailConfirmed = false,
		};

		var created = await userManager.CreateAsync(user);
		if (!created.Succeeded)
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.Failed);
		}

		var linked = await userManager.AddLoginAsync(user, new UserLoginInfo(identity.Provider, identity.ProviderKey, identity.Provider));
		if (!linked.Succeeded)
		{
			// Compensate so a failed link never leaves an orphaned account behind.
			_ = await userManager.DeleteAsync(user);
			return ExternalLoginResult.Fail(ExternalLoginOutcome.Failed);
		}

		return ExternalLoginResult.Ok(user);
	}

	public async Task<ExternalLoginResult> LinkAsync(UniqueObjectId userId, ExternalIdentity identity, CancellationToken ct = default)
	{
		if (!IsValid(identity))
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.InvalidIdentity);
		}

		var user = await userManager.FindByIdAsync(userId.ToString());
		if (user is null)
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.NotFound);
		}

		// Reject a provider identity that is already linked (to this user or anyone else).
		var existingOwner = await userManager.FindByLoginAsync(identity.Provider, identity.ProviderKey);
		if (existingOwner is not null)
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.AlreadyLinked, existingOwner.Id == userId ? user : null);
		}

		// One external identity per provider per user keeps unlink and sign-in semantics unambiguous.
		var logins = await userManager.GetLoginsAsync(user);
		if (logins.Any(l => string.Equals(l.LoginProvider, identity.Provider, StringComparison.OrdinalIgnoreCase)))
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.AlreadyLinked, user);
		}

		var result = await userManager.AddLoginAsync(user, new UserLoginInfo(identity.Provider, identity.ProviderKey, identity.Provider));
		return result.Succeeded
			? ExternalLoginResult.Ok(user)
			: ExternalLoginResult.Fail(ExternalLoginOutcome.Failed, user);
	}

	public async Task<ExternalLoginResult> UnlinkAsync(UniqueObjectId userId, string providerKey, CancellationToken ct = default)
	{
		var user = await userManager.FindByIdAsync(userId.ToString());
		if (user is null)
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.NotFound);
		}

		var logins = await userManager.GetLoginsAsync(user);
		var login = logins.FirstOrDefault(l => string.Equals(l.LoginProvider, providerKey, StringComparison.OrdinalIgnoreCase));
		if (login is null)
		{
			return ExternalLoginResult.Fail(ExternalLoginOutcome.NotFound, user);
		}

		var hasPassword = await userManager.HasPasswordAsync(user);
		if (!hasPassword && logins.Count <= 1)
		{
			// Removing the only remaining sign-in method would lock the user out of their account.
			return ExternalLoginResult.Fail(ExternalLoginOutcome.LastSignInMethod, user);
		}

		var result = await userManager.RemoveLoginAsync(user, login.LoginProvider, login.ProviderKey);
		return result.Succeeded
			? ExternalLoginResult.Ok(user)
			: ExternalLoginResult.Fail(ExternalLoginOutcome.Failed, user);
	}

	public async Task<DtoAccountProviders> GetProvidersAsync(UniqueObjectId userId, CancellationToken ct = default)
	{
		var user = await userManager.FindByIdAsync(userId.ToString());
		if (user is null)
		{
			return new DtoAccountProviders([], false);
		}

		var logins = await userManager.GetLoginsAsync(user);
		var hasPassword = await userManager.HasPasswordAsync(user);
		var statuses = providers.Providers
			.Select(descriptor =>
			{
				var isLinked = logins.Any(l => string.Equals(l.LoginProvider, descriptor.Key, StringComparison.OrdinalIgnoreCase));
				var canUnlink = isLinked && (hasPassword || logins.Count > 1);
				return new DtoExternalProviderStatus(descriptor.Key, descriptor.DisplayName, isLinked, canUnlink);
			})
			.ToArray();

		return new DtoAccountProviders(statuses, hasPassword);
	}

	private static bool IsValid(ExternalIdentity identity) =>
		!string.IsNullOrWhiteSpace(identity.Provider)
		&& !string.IsNullOrWhiteSpace(identity.ProviderKey)
		&& identity.ProviderKey.Length <= 128;

	private async Task<string> GenerateUniqueUserNameAsync(ExternalIdentity identity, CancellationToken ct)
	{
		var baseName = Sanitize(identity.DisplayName);
		if (baseName.Length < 3)
		{
			baseName = Sanitize($"{identity.Provider}_{identity.ProviderKey}");
		}

		if (baseName.Length < 3)
		{
			baseName = "user";
		}

		for (var attempt = 0; attempt < 8; attempt++)
		{
			var candidate = attempt == 0
				? baseName
				: $"{Trim(baseName, MaxUserNameLength - 7)}_{RandomNumberGenerator.GetInt32(1000, 10000)}";
			if (await userManager.FindByNameAsync(candidate) is null)
			{
				return candidate;
			}
		}

		// Deterministic fallback: the provider key is unique per provider, so prefixing it guarantees a free name.
		var fallback = Trim($"{Sanitize(identity.Provider)}_{Sanitize(identity.ProviderKey)}", MaxUserNameLength);
		for (var attempt = 0; attempt < 8; attempt++)
		{
			var candidate = attempt == 0
				? fallback
				: $"{Trim(fallback, MaxUserNameLength - 5)}_{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}";
			if (await userManager.FindByNameAsync(candidate) is null)
			{
				return candidate;
			}
		}

		return $"user_{Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant()}";
	}

	private static string Sanitize(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return string.Empty;
		}

		var chars = value.Trim()
			.Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_')
			.ToArray();
		var sanitized = new string(chars).Trim('_', '.', '-');
		return Trim(sanitized, MaxUserNameLength);
	}

	private static string Trim(string value, int maxLength) =>
		value.Length <= maxLength ? value : value[..maxLength].TrimEnd('_', '.', '-');
}