using Definitions.DTO.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using System.Security.Claims;

namespace ObjectService.Identity.ExternalAuth;

public interface IIdentityTokenIssuer
{
	Task<DtoIdentityTokenResponse> CreateTokenResponseAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}

/// <summary>
/// Mints Identity bearer and refresh tokens using the same protectors and lifetimes as the built-in
/// <c>/v2/identity/login</c> endpoint, so exchanged sessions behave identically (including refresh
/// and security-stamp validation).
/// </summary>
public sealed class IdentityTokenIssuer(
	IOptionsMonitor<BearerTokenOptions> bearerTokenOptions,
	TimeProvider timeProvider) : IIdentityTokenIssuer
{
	public Task<DtoIdentityTokenResponse> CreateTokenResponseAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		var options = bearerTokenOptions.Get(IdentityConstants.BearerScheme);
		var now = timeProvider.GetUtcNow();

		var bearerTicket = new AuthenticationTicket(
			principal,
			new AuthenticationProperties { ExpiresUtc = now + options.BearerTokenExpiration },
			$"{IdentityConstants.BearerScheme}:AccessToken");
		var refreshTicket = new AuthenticationTicket(
			principal,
			new AuthenticationProperties { ExpiresUtc = now + options.RefreshTokenExpiration },
			$"{IdentityConstants.BearerScheme}:RefreshToken");

		var response = new DtoIdentityTokenResponse(
			"Bearer",
			options.BearerTokenProtector.Protect(bearerTicket),
			(long)options.BearerTokenExpiration.TotalSeconds,
			options.RefreshTokenProtector.Protect(refreshTicket));
		return Task.FromResult(response);
	}
}
