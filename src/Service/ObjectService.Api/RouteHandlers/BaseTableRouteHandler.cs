using Definitions.Web;

namespace ObjectService.RouteHandlers;

public static class BaseTableRouteHandler
{
	/// <summary>
	/// Maps only the read (GET) routes (list + get-by-id) for a handler.
	/// Use this for publicly-accessible read routes.
	/// </summary>
	public static void MapRoutes(
		ITableRouteHandler handler,
		IEndpointRouteBuilder parentRoute,
		IConfiguration config)
	{
		var baseRoute = parentRoute
			.MapGroup(handler.BaseRoute)
			.WithTags(handler.TagName);

		_ = baseRoute.MapGet(string.Empty, handler.ListDelegate);

		var resourceRoute = baseRoute.MapGroup(Routes.ResourceRoute);
		_ = resourceRoute.MapGet(string.Empty, handler.ReadDelegate);

		handler.MapAdditionalRoutes(baseRoute);
	}

	/// <summary>
	/// Maps only the write (POST/PUT/DELETE) routes for a handler,
	/// for use when write routes need a different authorization group than read routes.
	/// <paramref name="createPolicy"/> and <paramref name="modifyPolicy"/> are additional policies
	/// applied to the POST and PUT/DELETE endpoints respectively (on top of the parent group's policy).
	/// Unless <paramref name="allowWhenReadOnly"/> is <see langword="true"/>, each endpoint is guarded at
	/// request time by <see cref="ReadOnlyWriteGuard"/> so the runtime/configured backend read-only state
	/// takes effect immediately without a restart.
	/// </summary>
	public static void MapWriteRoutes(
		ITableRouteHandler handler,
		IEndpointRouteBuilder parentRoute,
		IConfiguration config,
		string? createPolicy = null,
		string? modifyPolicy = null,
		bool allowWhenReadOnly = false)
	{
		_ = config;

		var baseRoute = parentRoute
			.MapGroup(handler.BaseRoute)
			.WithTags(handler.TagName);

		var createEndpoint = baseRoute.MapPost(string.Empty, handler.CreateDelegate);
		if (createPolicy is not null)
		{
			_ = createEndpoint.RequireAuthorization(createPolicy);
		}

		if (!allowWhenReadOnly)
		{
			_ = createEndpoint.AddEndpointFilter((ctx, next) => ReadOnlyWriteGuard.InvokeAsync(ctx, next));
		}

		var resourceRoute = baseRoute.MapGroup(Routes.ResourceRoute);

		var updateEndpoint = resourceRoute.MapPut(string.Empty, handler.UpdateDelegate);
		if (modifyPolicy is not null)
		{
			_ = updateEndpoint.RequireAuthorization(modifyPolicy);
		}

		if (!allowWhenReadOnly)
		{
			_ = updateEndpoint.AddEndpointFilter((ctx, next) => ReadOnlyWriteGuard.InvokeAsync(ctx, next));
		}

		var deleteEndpoint = resourceRoute.MapDelete(string.Empty, handler.DeleteDelegate);
		if (modifyPolicy is not null)
		{
			_ = deleteEndpoint.RequireAuthorization(modifyPolicy);
		}

		if (!allowWhenReadOnly)
		{
			_ = deleteEndpoint.AddEndpointFilter((ctx, next) => ReadOnlyWriteGuard.InvokeAsync(ctx, next));
		}
	}

	/// <summary>
	/// Maps all routes (both read and write) for a handler.
	/// Use this for handlers where read and write share the same authorization level (e.g. admin-only).
	/// </summary>
	public static void MapAllRoutes(
		ITableRouteHandler handler,
		IEndpointRouteBuilder parentRoute,
		IConfiguration config)
	{
		MapRoutes(handler, parentRoute, config);
		MapWriteRoutes(handler, parentRoute, config);
	}
}
