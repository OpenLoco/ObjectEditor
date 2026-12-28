using Definitions.DTO;
using Definitions.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ObjectService.Identity;
using ObjectService.Services;
using System.Security.Claims;

namespace ObjectService.RouteHandlers.TableHandlers;

public class ObjectPackRouteHandler : ITableRouteHandler
{
	public string BaseRoute => Routes.ObjectPacks;
	public Delegate ListDelegate => ListAsync;
	public Delegate CreateDelegate => CreateAsync;
	public Delegate ReadDelegate => ReadAsync;
	public Delegate UpdateDelegate => UpdateAsync;
	public Delegate DeleteDelegate => DeleteAsync;
	public void MapRoutes(IEndpointRouteBuilder e) => BaseTableRouteHandler.MapRoutes(this, e, e.ServiceProvider.GetRequiredService<IConfiguration>());
	public void MapAdditionalRoutes(IEndpointRouteBuilder p)
	{
		var resourceRoute = p.MapGroup(Routes.ResourceRoute);
		_ = resourceRoute.MapGet(Routes.File, GetPackFileAsync);
		_ = resourceRoute.MapGet(Routes.Descriptor, GetDescriptorAsync);
	}

	async Task<IResult> ListAsync([FromServices] IObjectPackService svc, CancellationToken ct) => Results.Ok(await svc.ListEntriesAsync(ct));
	async Task<IResult> ReadAsync(HttpContext httpContext, UniqueObjectId id, [FromServices] IObjectPackService svc, CancellationToken ct)
	{
		var callerId = TryGetUserId(httpContext, out var userId) ? userId : (UniqueObjectId?)null;
		var pack = await svc.GetPackAsync(id, callerId, ct);
		return pack != null ? Results.Ok(pack) : Results.NotFound();
	}
	async Task<IResult> GetDescriptorAsync([FromRoute] UniqueObjectId id, [FromServices] IObjectPackService svc, CancellationToken ct)
	{
		var descriptor = await svc.GetDescriptorAsync(id, ct);
		return descriptor != null ? Results.Ok(descriptor) : Results.NotFound();
	}

	async Task<IResult> GetPackFileAsync([FromRoute] UniqueObjectId id, [FromServices] IObjectPackService svc, CancellationToken ct)
	{
		var (stream, name) = await svc.GetPackFileAsync(id, ct);
		return stream != null ? Results.File(stream, "application/zip", name) : Results.NotFound();
	}

	async Task<IResult> CreateAsync(
		[FromBody] DtoItemPackDescriptor<DtoObjectEntry> request,
		HttpContext httpContext,
		[FromServices] IObjectPackService svc,
		CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(request.Name))
		{
			return Results.Problem("Name required", statusCode: StatusCodes.Status400BadRequest);
		}

		if (!TryGetUserId(httpContext, out var userId))
		{
			return Results.Unauthorized();
		}

		try
		{
			var result = await svc.CreatePackAsync(request, userId, httpContext.User.IsCurator(), ct);
			return result.Outcome == PackOperationOutcome.Ok
				? Results.Created($"{Routes.Prefix}{BaseRoute}/{result.Value!.Id}", result.Value)
				: Results.Problem(result.ErrorMessage, statusCode: StatusCodes.Status400BadRequest);
		}
		catch (DbUpdateException ex) when (DbExceptionHelpers.IsUniqueConstraintViolation(ex))
		{
			return Results.Problem("A pack with the same name already exists.", statusCode: StatusCodes.Status409Conflict);
		}
	}

	async Task<IResult> UpdateAsync(
		[FromRoute] UniqueObjectId id,
		[FromBody] DtoObjectPackDescriptor request,
		HttpContext httpContext,
		[FromServices] IObjectPackService svc,
		CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(request.Name))
		{
			return Results.Problem("Name required", statusCode: StatusCodes.Status400BadRequest);
		}

		if (!TryGetUserId(httpContext, out var userId))
		{
			return Results.Unauthorized();
		}

		try
		{
			var result = await svc.UpdateAsync(
				id,
				request,
				userId,
				httpContext.User.HasPermission(LocoPermissions.ObjectPacksModify),
				httpContext.User.IsCurator(),
				ct);

			return result.Outcome switch
			{
				PackOperationOutcome.Ok => Results.Ok(result.Value),
				PackOperationOutcome.NotFound => Results.NotFound(),
				PackOperationOutcome.Forbidden => Results.Problem(result.ErrorMessage, statusCode: StatusCodes.Status403Forbidden),
				_ => Results.Problem(result.ErrorMessage, statusCode: StatusCodes.Status400BadRequest),
			};
		}
		catch (DbUpdateException ex) when (DbExceptionHelpers.IsUniqueConstraintViolation(ex))
		{
			return Results.Problem("A pack with the same name already exists.", statusCode: StatusCodes.Status409Conflict);
		}
	}

	async Task<IResult> DeleteAsync(
		[FromRoute] UniqueObjectId id,
		HttpContext httpContext,
		[FromServices] IObjectPackService svc,
		CancellationToken ct)
	{
		if (!TryGetUserId(httpContext, out var userId))
		{
			return Results.Unauthorized();
		}

		var result = await svc.DeleteAsync(id, userId, httpContext.User.HasPermission(LocoPermissions.ObjectPacksModify), ct);
		return result.Outcome switch
		{
			PackOperationOutcome.Ok => Results.Ok(),
			PackOperationOutcome.NotFound => Results.NotFound(),
			PackOperationOutcome.Forbidden => Results.Problem(result.ErrorMessage, statusCode: StatusCodes.Status403Forbidden),
			_ => Results.BadRequest(),
		};
	}

	internal static async Task<IResult> ListMineAsync(
		HttpContext httpContext,
		[FromServices] IObjectPackService svc,
		CancellationToken ct)
	{
		if (!TryGetUserId(httpContext, out var userId))
		{
			return Results.Unauthorized();
		}

		return Results.Ok(await svc.ListEntriesForOwnerAsync(userId, ct));
	}

	private static bool TryGetUserId(HttpContext httpContext, out UniqueObjectId userId)
	{
		userId = 0;
		var claim = httpContext.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
		return !string.IsNullOrEmpty(claim) && ulong.TryParse(claim, out userId);
	}
}