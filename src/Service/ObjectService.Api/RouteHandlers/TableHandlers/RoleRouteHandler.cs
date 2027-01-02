using Definitions;
using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.AspNetCore.Mvc;
using ObjectService.Services;

namespace ObjectService.RouteHandlers.TableHandlers;

/// <summary>
/// Role administration routes under <c>/v2/roles</c>. Reads are available to authenticated users (the
/// user editor needs the role list); every mutation and the detail view are admin-only.
/// </summary>
public class RoleRouteHandler : ITableRouteHandler
{
	public string BaseRoute => Routes.Roles;
	public Delegate ListDelegate => ListAsync;
	public Delegate CreateDelegate => CreateAsync;
	public Delegate ReadDelegate => ReadAsync;
	public Delegate UpdateDelegate => UpdateAsync;
	public Delegate DeleteDelegate => DeleteAsync;

	public void MapRoutes(IEndpointRouteBuilder e)
		=> BaseTableRouteHandler.MapRoutes(this, e, e.ServiceProvider.GetRequiredService<IConfiguration>());

	public void MapAdditionalRoutes(IEndpointRouteBuilder baseRoute)
	{
		var resourceRoute = baseRoute.MapGroup(Routes.ResourceRoute);
		_ = resourceRoute.MapGet(Routes.Detail, GetDetailAsync).RequireAuthorization("AdminOnly");
		_ = resourceRoute.MapPost(Routes.ClaimsSubRoute, ToggleClaimAsync).RequireAuthorization("AdminOnly");
	}

	async Task<IResult> ListAsync([FromServices] IRoleService svc, CancellationToken ct)
		=> Results.Ok(await svc.ListAsync(ct));

	async Task<IResult> ReadAsync([FromRoute] UniqueObjectId id, [FromServices] IRoleService svc, CancellationToken ct)
	{
		var role = await svc.GetAsync(id, ct);
		return role != null ? Results.Ok(role) : Results.NotFound();
	}

	async Task<IResult> CreateAsync([FromBody] DtoRoleCreateRequest request, [FromServices] IRoleService svc, CancellationToken ct)
	{
		var result = await svc.CreateAsync(request.Name, ct);
		return result.Success
			? Results.Created($"{Routes.Prefix}{Routes.Roles}/{result.Value!.Id}", result.Value)
			: ToProblem(result);
	}

	async Task<IResult> UpdateAsync([FromRoute] UniqueObjectId id, [FromBody] DtoRoleUpdateRequest request, [FromServices] IRoleService svc, CancellationToken ct)
	{
		var result = await svc.RenameAsync(id, request.Name, ct);
		return result.Success ? Results.Ok(result.Value) : ToProblem(result);
	}

	async Task<IResult> DeleteAsync([FromRoute] UniqueObjectId id, [FromServices] IRoleService svc, CancellationToken ct)
	{
		var result = await svc.DeleteAsync(id, ct);
		return result.Success ? Results.Ok() : ToProblem(result);
	}

	async Task<IResult> GetDetailAsync([FromRoute] UniqueObjectId id, [FromServices] IRoleService svc, CancellationToken ct)
	{
		var detail = await svc.GetDetailAsync(id, ct);
		return detail != null ? Results.Ok(detail) : Results.NotFound();
	}

	async Task<IResult> ToggleClaimAsync([FromRoute] UniqueObjectId id, [FromBody] DtoRoleClaimRequest request, [FromServices] IRoleService svc, CancellationToken ct)
	{
		var result = await svc.ToggleClaimAsync(id, request.Claim, ct);
		return result.Success ? Results.Ok(result.Value) : ToProblem(result);
	}

	static IResult ToProblem<T>(RoleOperationResult<T> result)
		=> result.StatusCode == StatusCodes.Status404NotFound
			? Results.NotFound()
			: Results.Problem(result.ErrorMessage, statusCode: result.StatusCode);
}
