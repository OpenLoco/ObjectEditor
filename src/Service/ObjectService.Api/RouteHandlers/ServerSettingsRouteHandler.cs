using Definitions.DTO;
using Definitions.Web;
using Microsoft.AspNetCore.Mvc;
using ObjectService.Services;

namespace ObjectService.RouteHandlers;

/// <summary>
/// Admin-only runtime server settings under <c>/v2/server/settings</c>. Deliberately mapped without the
/// backend read-only guard so an administrator can always turn read-only mode back off.
/// </summary>
public static class ServerSettingsRouteHandler
{
	private const int MaxMaintenanceMessageLength = 512;

	public static void MapRoutes(IEndpointRouteBuilder v2)
	{
		var group = v2
			.MapGroup(Routes.Server)
			.WithTags("Server")
			.RequireAuthorization("AdminOnly");

		_ = group.MapGet(Routes.Settings, GetAsync);
		_ = group.MapPut(Routes.Settings, UpdateAsync);
	}

	static async Task<IResult> GetAsync([FromServices] IServerSettingsService settings, CancellationToken ct)
		=> Results.Ok(await settings.GetAsync(ct));

	static async Task<IResult> UpdateAsync(
		[FromBody] DtoServerSettingsUpdate request,
		[FromServices] IServerSettingsService settings,
		CancellationToken ct)
	{
		if (request.MaintenanceMessage is { Length: > MaxMaintenanceMessageLength })
		{
			return Results.Problem(
				$"Maintenance message must be at most {MaxMaintenanceMessageLength} characters.",
				statusCode: StatusCodes.Status400BadRequest);
		}

		return Results.Ok(await settings.UpdateAsync(request, ct));
	}
}
