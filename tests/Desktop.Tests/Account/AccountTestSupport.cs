using Definitions;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.ObjectModels.Objects.Vehicle;
using Definitions.ObjectModels.Types;
using Gui.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Tests.Account;

internal sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? Authorization, string? Body);

internal sealed class SharedTestHttpMessageHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> responder) : HttpMessageHandler
{
	readonly object gate = new();
	readonly List<RecordedRequest> requests = [];

	public IReadOnlyList<RecordedRequest> Requests
	{
		get
		{
			lock (gate)
			{
				return [.. requests];
			}
		}
	}

	public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web);

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		lock (gate)
		{
			requests.Add(new RecordedRequest(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), body));
		}

		return responder(request, body);
	}

	protected override void Dispose(bool disposing)
	{
		// Keep the shared fake usable across the short-lived anonymous clients created by ApiClient.
	}

	public static HttpResponseMessage Json<T>(T value, HttpStatusCode status = HttpStatusCode.OK)
		=> new(status)
		{
			Content = new StringContent(JsonSerializer.Serialize(value, JsonOptions), Encoding.UTF8, "application/json"),
		};

	public static HttpResponseMessage Problem(HttpStatusCode status, string detail)
		=> Json(new { title = status.ToString(), detail }, status);

	public static HttpResponseMessage Empty(HttpStatusCode status = HttpStatusCode.OK)
		=> new(status);
}

internal sealed class PassthroughSecretProtector : ISecretProtector
{
	public byte[] Protect(byte[] plaintext) => plaintext;
	public byte[] Unprotect(byte[] ciphertext) => ciphertext;
}

internal sealed class FakeUserDialogs(bool confirmResult = true) : IUserDialogs
{
	public int ConfirmCalls { get; private set; }

	public Task<bool> ConfirmAsync(string title, string message)
	{
		ConfirmCalls++;
		return Task.FromResult(confirmResult);
	}
}

internal sealed class FakeBrowserLauncher : IBrowserLauncher
{
	public Uri? LastOpenedUri { get; private set; }
	public string CallbackCode { get; set; } = "native-code";
	public string? CallbackError { get; set; }
	public bool CallbackCompleted { get; private set; }

	public void Open(Uri uri)
	{
		LastOpenedUri = uri;
		var query = ParseQuery(uri.Query);
		if (!query.TryGetValue("redirect_uri", out var redirectUri) || !query.TryGetValue("state", out var state))
		{
			return;
		}

		_ = Task.Run(async () =>
		{
			await Task.Delay(25).ConfigureAwait(false);
			var callback = CallbackError is null
				? $"{redirectUri}?code={Uri.EscapeDataString(CallbackCode)}&state={Uri.EscapeDataString(state)}"
				: $"{redirectUri}?error={Uri.EscapeDataString(CallbackError)}&state={Uri.EscapeDataString(state)}";
			try
			{
				using var client = new HttpClient();
				using var response = await client.GetAsync(callback).ConfigureAwait(false);
				CallbackCompleted = true;
			}
			catch (HttpRequestException)
			{
				// The listener may already have been torn down; the login task will report the failure.
			}
		});
	}

	public static Dictionary<string, string> ParseQuery(string query)
	{
		var result = new Dictionary<string, string>(StringComparer.Ordinal);
		if (string.IsNullOrEmpty(query))
		{
			return result;
		}

		var trimmed = query[0] == '?' ? query[1..] : query;
		foreach (var pair in trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries))
		{
			var separator = pair.IndexOf('=');
			var key = separator < 0 ? pair : pair[..separator];
			var value = separator < 0 ? string.Empty : pair[(separator + 1)..];
			result[WebUtility.UrlDecode(key)] = WebUtility.UrlDecode(value);
		}

		return result;
	}
}

internal static class AccountTestData
{
	public static DtoCurrentUser User(
		ulong id = 1,
		string userName = "discord_user",
		IEnumerable<string>? roles = null,
		IEnumerable<string>? permissions = null,
		IEnumerable<DtoLinkedAuthor>? linkedAuthors = null)
		=> new(id, userName, string.Empty, false, [.. roles ?? []], [.. permissions ?? []], linkedAuthors is null ? null : [.. linkedAuthors]);

	public static DtoObjectEntry ObjectEntry(ulong id = 100, string displayName = "My Object", ObjectSource source = ObjectSource.Custom)
		=> new(id, "MYOBJ", displayName, 123, "desc", source, ObjectType.Vehicle, VehicleType.Train, ObjectAvailability.Available, null, null, new DateOnly(2026, 1, 2));

	public static DtoObjectPackListEntry ObjectPackEntry(ulong id = 200, string name = "My Pack")
		=> new(id, name, "pack desc", new DateOnly(2026, 1, 3), null, 0, 0, 1);

	public static DtoScenarioPackListEntry ScenarioPackEntry(ulong id = 300, string name = "My Scenario Pack")
		=> new(id, name, "scenario desc", new DateOnly(2026, 1, 4), null, 0, 0, 1);

	public static DtoExternalProviderDescriptor DiscordProvider { get; } = new("discord", "Discord");
	public static DtoExternalProviderDescriptor TestProvider { get; } = new("test", "Test Provider (Development)");

	public static DtoExternalExchangeResponse ExchangeResponse(DtoCurrentUser user, string accessToken = "access-token", string refreshToken = "refresh-token", long expiresIn = 3600)
		=> new(new DtoIdentityTokenResponse("Bearer", accessToken, expiresIn, refreshToken), user);

	public static string? GetQueryValue(Uri uri, string key)
		=> FakeBrowserLauncher.ParseQuery(uri.Query).TryGetValue(key, out var value) ? value : null;
}
