using System.Net;
using System.Text.Json;

namespace ObjectService.Web.Bff;

/// <summary>Represents a non-success response from the Object Service API, carrying ProblemDetails details.</summary>
public sealed class ApiException : Exception
{
	public HttpStatusCode StatusCode { get; }
	public string? Title { get; }
	public string? Detail { get; }
	public IReadOnlyDictionary<string, string[]> Errors { get; }

	public ApiException(
		HttpStatusCode statusCode,
		string message,
		string? title = null,
		string? detail = null,
		IReadOnlyDictionary<string, string[]>? errors = null)
		: base(message)
	{
		StatusCode = statusCode;
		Title = title;
		Detail = detail;
		Errors = errors ?? new Dictionary<string, string[]>();
	}

	public static async Task<ApiException> FromResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken = default)
	{
		string? title = null;
		string? detail = null;
		IReadOnlyDictionary<string, string[]>? errors = null;

		try
		{
			var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			if (!string.IsNullOrWhiteSpace(body))
			{
				using var document = JsonDocument.Parse(body);
				var root = document.RootElement;
				if (root.ValueKind == JsonValueKind.Object)
				{
					title = ReadString(root, "title");
					detail = ReadString(root, "detail");
					if (root.TryGetProperty("errors", out var errorsElement) && errorsElement.ValueKind == JsonValueKind.Object)
					{
						var parsed = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
						foreach (var property in errorsElement.EnumerateObject())
						{
							if (property.Value.ValueKind == JsonValueKind.Array)
							{
								parsed[property.Name] = property.Value.EnumerateArray()
									.Select(e => e.GetString() ?? string.Empty)
									.Where(s => s.Length > 0)
									.ToArray();
							}
						}

						errors = parsed;
					}
				}
				else if (root.ValueKind == JsonValueKind.String)
				{
					detail = root.GetString();
				}
			}
		}
		catch (JsonException)
		{
			// Non-JSON error bodies are fine; fall back to the status-code message below.
		}

		var message = FirstNonEmpty(detail, title, DefaultMessage(response.StatusCode))!;
		return new ApiException(response.StatusCode, message, title, detail, errors);
	}

	private static string? ReadString(JsonElement element, string propertyName)
		=> element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
			? value.GetString()
			: null;

	private static string? FirstNonEmpty(params string?[] values)
		=> values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

	public static string DefaultMessage(HttpStatusCode statusCode) => statusCode switch
	{
		HttpStatusCode.BadRequest => "The request was invalid.",
		HttpStatusCode.Unauthorized => "You must be signed in to perform this action.",
		HttpStatusCode.Forbidden => "You do not have permission to perform this action.",
		HttpStatusCode.NotFound => "The requested resource was not found.",
		HttpStatusCode.Conflict => "The request conflicts with existing data.",
		HttpStatusCode.TooManyRequests => "Too many requests. Please try again later.",
		_ => $"The server returned an error ({(int)statusCode}).",
	};
}