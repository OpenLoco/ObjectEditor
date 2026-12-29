using System.Net;

namespace ObjectService;

/// <summary>An API call failed with a non-success HTTP status and an optional problem-details message.</summary>
public sealed class ObjectServiceApiException(HttpStatusCode statusCode, string message, Exception? innerException = null)
	: Exception(message, innerException)
{
	public HttpStatusCode StatusCode { get; } = statusCode;

	public bool IsUnauthorized => StatusCode == HttpStatusCode.Unauthorized;

	public bool IsForbidden => StatusCode == HttpStatusCode.Forbidden;

	public bool IsNotFound => StatusCode == HttpStatusCode.NotFound;
}
