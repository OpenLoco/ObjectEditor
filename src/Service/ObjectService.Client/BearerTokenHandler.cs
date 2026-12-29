using System.Net;
using System.Net.Http.Headers;

namespace ObjectService;

/// <summary>
/// Adds the signed-in user's bearer token to outbound API requests and transparently refreshes and
/// retries once when the API rejects an expired token with 401. Guest requests pass through untouched.
/// </summary>
internal sealed class BearerTokenHandler(IApiSessionProvider sessionProvider) : DelegatingHandler
{
	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var token = await sessionProvider.GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
		if (token is null)
		{
			return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}

		// The request may be replayed after a refresh, so capture it (including its body) before the
		// first send. All Object Service request bodies are small JSON payloads (or base64 DAT data).
		var snapshot = await RequestSnapshot.CaptureAsync(request, cancellationToken).ConfigureAwait(false);

		var first = snapshot.CreateRequest();
		first.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
		var response = await base.SendAsync(first, cancellationToken).ConfigureAwait(false);
		if (response.StatusCode != HttpStatusCode.Unauthorized)
		{
			return response;
		}

		response.Dispose();
		var refreshed = await sessionProvider.RefreshAsync(token.AccessToken, cancellationToken).ConfigureAwait(false);
		var retry = snapshot.CreateRequest();
		if (refreshed is not null)
		{
			retry.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
		}

		return await base.SendAsync(retry, cancellationToken).ConfigureAwait(false);
	}

	private sealed class RequestSnapshot
	{
		public required HttpMethod Method { get; init; }
		public required Uri? RequestUri { get; init; }
		public required Version Version { get; init; }
		public required HttpVersionPolicy VersionPolicy { get; init; }
		public byte[]? Body { get; init; }
		public required List<KeyValuePair<string, string[]>> Headers { get; init; }
		public required List<KeyValuePair<string, string[]>> ContentHeaders { get; init; }

		public static async Task<RequestSnapshot> CaptureAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			byte[]? body = null;
			if (request.Content is not null)
			{
				body = await request.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
			}

			return new RequestSnapshot
			{
				Method = request.Method,
				RequestUri = request.RequestUri,
				Version = request.Version,
				VersionPolicy = request.VersionPolicy,
				Body = body,
				Headers = [.. request.Headers
					.Where(h => !string.Equals(h.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
					.Select(h => new KeyValuePair<string, string[]>(h.Key, [.. h.Value]))],
				ContentHeaders = request.Content is null
					? []
					: [.. request.Content.Headers.Select(h => new KeyValuePair<string, string[]>(h.Key, [.. h.Value]))],
			};
		}

		public HttpRequestMessage CreateRequest()
		{
			var request = new HttpRequestMessage(Method, RequestUri)
			{
				Version = Version,
				VersionPolicy = VersionPolicy,
			};

			foreach (var (key, values) in Headers)
			{
				_ = request.Headers.TryAddWithoutValidation(key, values);
			}

			if (Body is not null)
			{
				var content = new ByteArrayContent(Body);
				foreach (var (key, values) in ContentHeaders)
				{
					_ = content.Headers.TryAddWithoutValidation(key, values);
				}

				request.Content = content;
			}

			return request;
		}
	}
}
