using Definitions.Database;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace ObjectService.Identity;

/// <summary>
/// Rejects authenticated principals whose backing user row has been deleted. Identity bearer tokens are
/// stateless and are not revalidated per request by default, so without this a deleted account's token
/// would keep authenticating until it expired. The security stamp is deliberately not compared here:
/// ordinary user updates (display name changes, linking a provider) rotate it and the framework issues
/// no replacement token, so per-request stamp matching would sign users out after routine edits. Stamp
/// enforcement remains on refresh-token validation and cookies.
/// </summary>
public sealed class ActiveUserValidationMiddleware(RequestDelegate next)
{
	public async Task InvokeAsync(HttpContext context, LocoDbContext db)
	{
		var user = context.User;
		if (user.Identity?.IsAuthenticated != true)
		{
			await next(context);
			return;
		}

		var validIdentities = new List<ClaimsIdentity>(user.Identities.Count());
		var invalid = false;

		foreach (var identity in user.Identities)
		{
			if (!identity.IsAuthenticated || identity.AuthenticationType == DevAuthenticationHandler.SchemeName)
			{
				validIdentities.Add(identity);
				continue;
			}

			var valid = ulong.TryParse(identity.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)
				&& await db.Users.AsNoTracking().AnyAsync(u => u.Id == userId, context.RequestAborted);

			if (valid)
			{
				validIdentities.Add(identity);
			}
			else
			{
				invalid = true;
			}
		}

		if (!invalid)
		{
			await next(context);
			return;
		}

		context.User = new ClaimsPrincipal(new ClaimsIdentity());

		// Authorization middleware re-authenticates from the cached scheme result, so an invalid
		// principal must be challenged here to avoid falling through with the stale identity.
		var endpoint = context.GetEndpoint();
		if (endpoint?.Metadata.GetMetadata<IAuthorizeData>() is not null
			&& endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
		{
			await context.ChallengeAsync();
			return;
		}

		await next(context);
	}
}

public static class ActiveUserValidationMiddlewareExtensions
{
	public static IApplicationBuilder UseActiveUserValidation(this IApplicationBuilder app)
		=> app.UseMiddleware<ActiveUserValidationMiddleware>();
}
