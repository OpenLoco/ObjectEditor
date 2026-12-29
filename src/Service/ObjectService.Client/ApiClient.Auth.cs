using Definitions;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.Extensions.Logging;
using System.IO.Hashing;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace ObjectService;

public partial class ApiClient
{
	static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

	// ---- identity / account ----

	public async Task<IReadOnlyList<DtoExternalProviderDescriptor>> GetExternalProvidersAsync(CancellationToken cancellationToken = default)
	{
		using var client = CreateAnonymousHttpClient();
		return await SendRequiredAsync<IReadOnlyList<DtoExternalProviderDescriptor>>(
			client,
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.IdentityExternalProviders),
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Exchanges a one-time native sign-in code for an API token pair using the desktop's PKCE
	/// verifier. No confidential client secret is required or embedded.
	/// </summary>
	public async Task<DtoExternalExchangeResponse> ExchangeExternalNativeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken = default)
	{
		using var client = CreateAnonymousHttpClient();
		return await SendRequiredAsync<DtoExternalExchangeResponse>(
			client,
			() => new HttpRequestMessage(HttpMethod.Post, Routes.Prefix + Routes.IdentityExternalExchange)
			{
				Content = JsonContent.Create(new DtoExternalExchangeRequest(code, codeVerifier), options: WebJsonOptions),
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Refreshes an access token using the built-in Identity refresh endpoint. This uses a client
	/// without the bearer-token handler so a failed refresh cannot recursively trigger another refresh.
	/// </summary>
	public async Task<DtoAccessTokenResponse> RefreshIdentityTokenAsync(string refreshToken, CancellationToken cancellationToken = default)
	{
		using var client = CreateAnonymousHttpClient();
		using var request = new HttpRequestMessage(HttpMethod.Post, Routes.Prefix + Routes.IdentityRefresh)
		{
			Content = JsonContent.Create(new { refreshToken }, options: WebJsonOptions),
		};
		using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		if (!response.IsSuccessStatusCode)
		{
			Logger.LogWarning("Identity token refresh failed with status {StatusCode}", (int)response.StatusCode);
			var message = await ReadErrorMessageAsync(response, cancellationToken).ConfigureAwait(false);
			throw new ObjectServiceApiException(response.StatusCode, message);
		}

		var token = await response.Content.ReadFromJsonAsync<DtoAccessTokenResponse>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
		return token ?? throw new ObjectServiceApiException(HttpStatusCode.BadGateway, "The Object Service returned an empty refresh response.");
	}

	public async Task<DtoCurrentUser> GetCurrentUserAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.IdentityManageMe),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<DtoCurrentUser>(response, cancellationToken).ConfigureAwait(false);
	}

	// ---- signed-in user's cloud content ----

	public async Task<IReadOnlyList<DtoObjectEntry>> ListMineObjectsAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, $"{Routes.Prefix}{Routes.Objects}{Routes.Mine}"),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<IReadOnlyList<DtoObjectEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Uploads the supplied DAT bytes as a new cloud object version. Because object identity is the
	/// DAT content hash, an edited object is published as a new object owned by the signed-in account.
	/// The full descriptor is returned; non-success statuses (including 202 when identical content
	/// already exists) throw <see cref="ObjectServiceApiException"/> so callers can react.
	/// </summary>
	public async Task<DtoObjectPostResponse> UploadDatFileDetailedAsync(
		byte[] datFileBytes,
		DateOnly creationDate,
		DateOnly modifiedDate,
		ObjectAvailability availability = ObjectAvailability.Available,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(datFileBytes);
		if (datFileBytes.Length == 0)
		{
			throw new ArgumentException("DAT bytes must not be empty.", nameof(datFileBytes));
		}

		var request = new DtoObjectPost(
			Convert.ToBase64String(datFileBytes),
			XxHash3.HashToUInt64(datFileBytes),
			availability,
			creationDate,
			modifiedDate);
		using var response = await SendAuthenticatedAsync(
			() => JsonRequest(HttpMethod.Post, Routes.Prefix + Routes.Objects, request),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.Accepted)
		{
			// 202 is a success status code, but the Object Service uses it to mean "identical content
			// already exists". Surface it as a typed duplicate response instead of deserialising the
			// problem body as a descriptor.
			var duplicateMessage = await ReadErrorMessageAsync(response, cancellationToken).ConfigureAwait(false);
			throw new ObjectServiceApiException(HttpStatusCode.Accepted, duplicateMessage);
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<DtoObjectPostResponse>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<DtoObjectEntry>> ListLikedObjectsAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.MeLikes),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<IReadOnlyList<DtoObjectEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<bool> DeleteObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Delete, $"{Routes.Prefix}{Routes.Objects}/{id}"),
			cancellationToken).ConfigureAwait(false);
		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return true;
	}

	public async Task<DtoObjectPostResponse?> UpdateObjectAsyncDetailed(UniqueObjectId id, DtoObjectPostResponse request, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => JsonRequest(HttpMethod.Put, $"{Routes.Prefix}{Routes.Objects}/{id}", request),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await response.Content.ReadFromJsonAsync<DtoObjectPostResponse>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<DtoObjectPackListEntry>> ListMyObjectPacksAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.MeObjectPacks),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<IReadOnlyList<DtoObjectPackListEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<DtoScenarioPackListEntry>> ListMyScenarioPacksAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.MeScenarioPacks),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<IReadOnlyList<DtoScenarioPackListEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<DtoObjectPackListEntry>> ListObjectPackEntriesAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.ObjectPacks),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<IReadOnlyList<DtoObjectPackListEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<IReadOnlyList<DtoScenarioPackListEntry>> ListScenarioPackEntriesAsync(CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, Routes.Prefix + Routes.ScenarioPacks),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<IReadOnlyList<DtoScenarioPackListEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<DtoObjectPackDescriptor?> GetObjectPackDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, $"{Routes.Prefix}{Routes.ObjectPacks}/{id}{Routes.Descriptor}"),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await response.Content.ReadFromJsonAsync<DtoObjectPackDescriptor>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
	}

	public async Task<DtoItemPackEntry> CreateObjectPackAsync(DtoItemPackDescriptor<DtoObjectEntry> request, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => JsonRequest(HttpMethod.Post, Routes.Prefix + Routes.ObjectPacks, request),
			cancellationToken).ConfigureAwait(false);
		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<DtoItemPackEntry>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<DtoObjectPackDescriptor?> UpdateObjectPackAsync(DtoObjectPackDescriptor request, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => JsonRequest(HttpMethod.Put, $"{Routes.Prefix}{Routes.ObjectPacks}/{request.Id}", request),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await response.Content.ReadFromJsonAsync<DtoObjectPackDescriptor>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
	}

	public async Task<bool> DeleteObjectPackAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Delete, $"{Routes.Prefix}{Routes.ObjectPacks}/{id}"),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return false;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return true;
	}

	public async Task<DtoScenarioPackDescriptor?> GetScenarioPackDescriptorAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Get, $"{Routes.Prefix}{Routes.ScenarioPacks}/{id}{Routes.Descriptor}"),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await response.Content.ReadFromJsonAsync<DtoScenarioPackDescriptor>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
	}

	public async Task<DtoItemPackDescriptor<DtoScenarioEntry>> CreateScenarioPackAsync(DtoItemPackDescriptor<DtoScenarioEntry> request, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => JsonRequest(HttpMethod.Post, Routes.Prefix + Routes.ScenarioPacks, request),
			cancellationToken).ConfigureAwait(false);
		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<DtoItemPackDescriptor<DtoScenarioEntry>>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<DtoScenarioPackDescriptor?> UpdateScenarioPackAsync(DtoScenarioPackDescriptor request, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => JsonRequest(HttpMethod.Put, $"{Routes.Prefix}{Routes.ScenarioPacks}/{request.Id}", request),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return null;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return await response.Content.ReadFromJsonAsync<DtoScenarioPackDescriptor>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
	}

	public async Task<bool> DeleteScenarioPackAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Delete, $"{Routes.Prefix}{Routes.ScenarioPacks}/{id}"),
			cancellationToken).ConfigureAwait(false);
		if (response.StatusCode == HttpStatusCode.NotFound)
		{
			return false;
		}

		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		return true;
	}

	public async Task<DtoObjectLikeState> LikeObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Put, $"{Routes.Prefix}{Routes.Objects}/{id}{Routes.Like}"),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<DtoObjectLikeState>(response, cancellationToken).ConfigureAwait(false);
	}

	public async Task<DtoObjectLikeState> UnlikeObjectAsync(UniqueObjectId id, CancellationToken cancellationToken = default)
	{
		using var response = await SendAuthenticatedAsync(
			() => new HttpRequestMessage(HttpMethod.Delete, $"{Routes.Prefix}{Routes.Objects}/{id}{Routes.Like}"),
			cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<DtoObjectLikeState>(response, cancellationToken).ConfigureAwait(false);
	}

	// ---- transport helpers ----

	async Task<HttpResponseMessage> SendAuthenticatedAsync(
		Func<HttpRequestMessage> requestFactory,
		CancellationToken cancellationToken)
	{
		using var request = requestFactory();
		return await WebClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
	}

	async Task<T> SendRequiredAsync<T>(HttpClient client, Func<HttpRequestMessage> requestFactory, CancellationToken cancellationToken)
	{
		using var request = requestFactory();
		using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
		return await ReadRequiredAsync<T>(response, cancellationToken).ConfigureAwait(false);
	}

	static HttpRequestMessage JsonRequest(HttpMethod method, string route, object? body = null)
		=> new(method, route)
		{
			Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: WebJsonOptions),
		};

	static async Task<T> ReadRequiredAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
		var value = await response.Content.ReadFromJsonAsync<T>(WebJsonOptions, cancellationToken).ConfigureAwait(false);
		return value ?? throw new ObjectServiceApiException(HttpStatusCode.BadGateway, "The Object Service returned an empty or invalid response.");
	}

	static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		if (response.IsSuccessStatusCode)
		{
			return;
		}

		var message = await ReadErrorMessageAsync(response, cancellationToken).ConfigureAwait(false);
		throw new ObjectServiceApiException(response.StatusCode, message);
	}

	static async Task<string> ReadErrorMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
	{
		try
		{
			var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			if (!string.IsNullOrWhiteSpace(body))
			{
				try
				{
					using var document = JsonDocument.Parse(body);
					if (document.RootElement.ValueKind == JsonValueKind.Object)
					{
						if (document.RootElement.TryGetProperty("detail", out var detail)
							&& detail.ValueKind == JsonValueKind.String
							&& !string.IsNullOrWhiteSpace(detail.GetString()))
						{
							return detail.GetString()!;
						}

						if (document.RootElement.TryGetProperty("title", out var title)
							&& title.ValueKind == JsonValueKind.String
							&& !string.IsNullOrWhiteSpace(title.GetString()))
						{
							return title.GetString()!;
						}
					}
				}
				catch (JsonException)
				{
					// Fall back to the raw body below.
				}

				return body.Trim();
			}
		}
		catch (InvalidOperationException)
		{
			// Content may not be available; fall back to the reason phrase.
		}

		return response.ReasonPhrase is { Length: > 0 } reason
			? reason
			: $"The Object Service returned {(int)response.StatusCode}.";
	}
}
