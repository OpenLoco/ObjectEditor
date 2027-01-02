using ObjectService.Services;

namespace ObjectService.RouteHandlers;

/// <summary>
/// Enforces <c>ObjectService:BackendReadOnly</c> (or an administrator's runtime override) at request
/// time for game-data write endpoints, so toggling read-only mode takes effect immediately without a
/// restart. Admin maintenance routes (server settings, users, roles, availability overrides) are
/// mapped without this filter so an administrator can never lock themselves out.
/// </summary>
public static class ReadOnlyWriteGuard
{
	public static async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		var settings = context.HttpContext.RequestServices.GetRequiredService<IServerSettingsService>();
		if (await settings.IsBackendReadOnlyAsync(context.HttpContext.RequestAborted))
		{
			return Results.Problem(
				title: "Read-only mode",
				detail: "The Object Service is in read-only mode. Writes are currently disabled by an administrator.",
				statusCode: StatusCodes.Status503ServiceUnavailable);
		}

		return await next(context);
	}
}
