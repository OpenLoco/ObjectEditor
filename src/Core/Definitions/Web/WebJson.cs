using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Definitions.Web;

/// <summary>
/// Trim-safe JSON helpers backed by <see cref="WebJsonContext"/>. All types exchanged with the object
/// service must be registered in the context; a missing registration fails loudly instead of falling
/// back to reflection (which is disabled in trimmed builds).
/// </summary>
public static class WebJson
{
	public static JsonTypeInfo GetTypeInfo(Type type)
		=> WebJsonContext.Default.GetTypeInfo(type)
			?? throw new InvalidOperationException($"Type '{type.FullName}' is not registered in {nameof(WebJsonContext)}.");

	public static JsonContent CreateContent(object? body)
	{
		ArgumentNullException.ThrowIfNull(body);
		return JsonContent.Create(body, GetTypeInfo(body.GetType()));
	}

	public static async Task<T?> ReadAsync<T>(HttpContent content, CancellationToken cancellationToken = default)
		=> (T?)await content.ReadFromJsonAsync(typeof(T), WebJsonContext.Default, cancellationToken).ConfigureAwait(false);
}
