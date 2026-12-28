using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace ObjectService.Web.Bff;

/// <summary>
/// Resolves the current server-side BFF session in both static SSR requests (via HttpContext) and
/// interactive circuits (via AuthenticationStateProvider), where the request HttpContext is unavailable.
/// </summary>
public sealed class BffSessionAccessor(
	IHttpContextAccessor httpContextAccessor,
	BffSessionStore sessionStore,
	AuthenticationStateProvider authenticationStateProvider)
{
	public async ValueTask<BffSession?> GetSessionAsync(CancellationToken cancellationToken = default)
	{
		if (httpContextAccessor.HttpContext is { } context)
		{
			var requestSessionId = context.User.FindFirstValue(BffClaimTypes.SessionId);
			return requestSessionId is not null && sessionStore.TryGet(requestSessionId, out var requestSession)
				? requestSession
				: null;
		}

		var state = await authenticationStateProvider.GetAuthenticationStateAsync();
		var circuitSessionId = state.User.FindFirstValue(BffClaimTypes.SessionId);
		return circuitSessionId is not null && sessionStore.TryGet(circuitSessionId, out var circuitSession)
			? circuitSession
			: null;
	}
}