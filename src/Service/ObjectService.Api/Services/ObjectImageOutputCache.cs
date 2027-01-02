using Microsoft.AspNetCore.OutputCaching;

namespace ObjectService.Services;

/// <summary>
/// Shared tag and invalidation helper for the output-cached object image (and image metadata)
/// responses. Whenever an object's availability can change, its cached success responses must be
/// evicted so an unavailable object never keeps serving a previously cached image for up to 24 hours.
/// </summary>
public static class ObjectImageOutputCache
{
	public const string Tag = "object-images";

	public static ValueTask InvalidateAsync(IOutputCacheStore? store, CancellationToken ct = default)
		=> store is null ? ValueTask.CompletedTask : store.EvictByTagAsync(Tag, ct);
}
