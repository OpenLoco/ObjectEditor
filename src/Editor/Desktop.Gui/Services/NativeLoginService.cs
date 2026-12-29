using Definitions.DTO.Identity;
using Definitions.Web;
using Microsoft.Extensions.Logging;
using ObjectService;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Gui.Services;

public interface IBrowserLauncher
{
	void Open(Uri uri);
}

public sealed class SystemBrowserLauncher : IBrowserLauncher
{
	public void Open(Uri uri)
	{
		ArgumentNullException.ThrowIfNull(uri);
		var psi = new ProcessStartInfo
		{
			FileName = uri.AbsoluteUri,
			UseShellExecute = true,
		};
		using var process = Process.Start(psi);
	}
}

public sealed record NativeLoginResult(bool Success, DtoExternalExchangeResponse? Response = null, string? ErrorCode = null, string? ErrorMessage = null)
{
	public static NativeLoginResult Ok(DtoExternalExchangeResponse response) => new(true, Response: response);

	public static NativeLoginResult Fail(string errorCode, string? errorMessage = null) => new(false, ErrorCode: errorCode, ErrorMessage: errorMessage);
}

/// <summary>
/// Drives the public desktop OAuth flow: starts a loopback listener, opens the system browser at
/// the API challenge URL with a loopback redirect and PKCE S256 challenge, then exchanges the
/// returned one-time code with the PKCE verifier. No confidential client secret is involved.
/// </summary>
public sealed class NativeLoginService(
	ApiClient client,
	ILogger logger,
	IBrowserLauncher? browserLauncher = null,
	TimeProvider? timeProvider = null,
	TimeSpan? callbackTimeout = null)
{
	readonly IBrowserLauncher browser = browserLauncher ?? new SystemBrowserLauncher();
	readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
	readonly TimeSpan timeout = callbackTimeout ?? TimeSpan.FromMinutes(5);

	public async Task<NativeLoginResult> LoginAsync(string providerKey, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(providerKey))
		{
			return NativeLoginResult.Fail("provider_unavailable");
		}

		if (!Uri.TryCreate(client.ServerAddress, UriKind.Absolute, out var baseUri))
		{
			return NativeLoginResult.Fail("invalid_server");
		}

		try
		{
			var providers = await client.GetExternalProvidersAsync(cancellationToken).ConfigureAwait(false);
			var provider = providers.FirstOrDefault(p => string.Equals(p.Provider, providerKey, StringComparison.OrdinalIgnoreCase));
			if (provider is null)
			{
				return NativeLoginResult.Fail("provider_unavailable");
			}

			using var listener = new LoopbackCallbackListener();
			var state = CreateRandomUrlToken();
			var codeVerifier = CreateRandomUrlToken();
			var codeChallenge = ComputeChallenge(codeVerifier);
			var redirectUri = listener.RedirectUri;

			var challengePath = $"{Routes.Prefix}{Routes.IdentityExternal}/{Uri.EscapeDataString(provider.Provider)}{Routes.Challenge}"
				+ $"?redirect_uri={Uri.EscapeDataString(redirectUri)}"
				+ $"&code_challenge={Uri.EscapeDataString(codeChallenge)}"
				+ $"&code_challenge_method=S256"
				+ $"&state={Uri.EscapeDataString(state)}";
			var challengeUri = new Uri(baseUri, challengePath);

			logger.LogInformation("Starting native sign-in with provider {Provider}", provider.Provider);
			browser.Open(challengeUri);

			var callback = await listener.WaitForCallbackAsync(state, timeout, cancellationToken).ConfigureAwait(false);
			if (!string.IsNullOrEmpty(callback.Error))
			{
				return NativeLoginResult.Fail(callback.Error);
			}

			if (string.IsNullOrEmpty(callback.Code))
			{
				return NativeLoginResult.Fail("oauth_failed");
			}

			var exchange = await client.ExchangeExternalNativeCodeAsync(callback.Code, codeVerifier, cancellationToken).ConfigureAwait(false);
			if (exchange?.User is null || exchange.Tokens is null || string.IsNullOrEmpty(exchange.Tokens.AccessToken))
			{
				logger.LogWarning("The Object Service returned an invalid native sign-in response.");
				return NativeLoginResult.Fail("exchange_failed");
			}

			logger.LogInformation("Native sign-in succeeded for {UserName}", exchange.User.UserName);
			return NativeLoginResult.Ok(exchange);
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException or OperationCanceledException or System.ComponentModel.Win32Exception or InvalidOperationException)
		{
			logger.LogWarning("Native sign-in failed. Reason: {Reason}", ex.Message);
			return NativeLoginResult.Fail("exchange_failed");
		}
	}

	static string CreateRandomUrlToken()
		=> Base64UrlEncode(RandomNumberGenerator.GetBytes(32));

	static string ComputeChallenge(string verifier)
		=> Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

	static string Base64UrlEncode(byte[] bytes)
		=> Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

sealed record LoopbackCallbackResult(string? Code, string? Error);

sealed class LoopbackCallbackListener : IDisposable
{
	TcpListener listener;

	public LoopbackCallbackListener()
	{
		listener = new TcpListener(IPAddress.Loopback, 0);
		listener.Start();
		var port = ((IPEndPoint)listener.LocalEndpoint).Port;
		RedirectUri = $"http://127.0.0.1:{port}/callback";
	}

	public string RedirectUri { get; }

	public async Task<LoopbackCallbackResult> WaitForCallbackAsync(string expectedState, TimeSpan timeout, CancellationToken cancellationToken)
	{
		using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		timeoutCts.CancelAfter(timeout);

		const int maxRequests = 8;
		for (var attempt = 0; attempt < maxRequests; attempt++)
		{
			TcpClient client;
			try
			{
				client = await listener.AcceptTcpClientAsync(timeoutCts.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return new LoopbackCallbackResult(null, cancellationToken.IsCancellationRequested ? "cancelled" : "timeout");
			}

			using (client)
			{
				try
				{
					var requestTarget = await ReadRequestTargetAsync(client, timeoutCts.Token).ConfigureAwait(false);
					var parsed = ParseCallback(requestTarget, expectedState);
					if (parsed is null)
					{
						await WriteResponseAsync(client, 400, "Invalid sign-in callback.", timeoutCts.Token).ConfigureAwait(false);
						continue;
					}

					if (!string.IsNullOrEmpty(parsed.Error))
					{
						await WriteResponseAsync(client, 200, "Sign-in was not completed. You can close this window.", timeoutCts.Token).ConfigureAwait(false);
						return new LoopbackCallbackResult(null, parsed.Error);
					}

					await WriteResponseAsync(client, 200, "Sign-in complete. You can close this window and return to Object Editor.", timeoutCts.Token).ConfigureAwait(false);
					return parsed;
				}
				catch (Exception ex) when (ex is IOException or OperationCanceledException or SocketException)
				{
					if (timeoutCts.IsCancellationRequested)
					{
						return new LoopbackCallbackResult(null, cancellationToken.IsCancellationRequested ? "cancelled" : "timeout");
					}

					continue;
				}
			}
		}

		return new LoopbackCallbackResult(null, "oauth_failed");
	}

	static async Task<string?> ReadRequestTargetAsync(TcpClient client, CancellationToken cancellationToken)
	{
		var stream = client.GetStream();
		using var reader = new StreamReader(stream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);
		var requestLine = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		if (string.IsNullOrWhiteSpace(requestLine))
		{
			return null;
		}

		var parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return parts.Length >= 2 ? parts[1] : null;
	}

	static LoopbackCallbackResult? ParseCallback(string? requestTarget, string expectedState)
	{
		if (string.IsNullOrWhiteSpace(requestTarget) || !Uri.TryCreate(requestTarget, UriKind.RelativeOrAbsolute, out var uri))
		{
			return null;
		}

		// Relative targets such as "/callback?code=...&state=..." parse with UriKind.Relative; use a
		// dummy base so query parsing is reliable.
		if (!uri.IsAbsoluteUri)
		{
			if (!Uri.TryCreate("http://127.0.0.1" + requestTarget, UriKind.Absolute, out uri))
			{
				return null;
			}
		}

		if (!string.Equals(uri.AbsolutePath, "/callback", StringComparison.Ordinal))
		{
			return null;
		}

		var query = ParseQuery(uri.Query);
		_ = query.TryGetValue("state", out var state);
		if (string.IsNullOrEmpty(state) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state), Encoding.UTF8.GetBytes(expectedState)))
		{
			return null;
		}

		_ = query.TryGetValue("error", out var error);
		if (!string.IsNullOrEmpty(error))
		{
			return new LoopbackCallbackResult(null, error);
		}

		_ = query.TryGetValue("code", out var code);
		return string.IsNullOrEmpty(code) ? null : new LoopbackCallbackResult(code, null);
	}

	static Dictionary<string, string> ParseQuery(string query)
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

	static async Task WriteResponseAsync(TcpClient client, int statusCode, string message, CancellationToken cancellationToken)
	{
		var body = $"<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Object Editor sign-in</title></head><body><p>{WebUtility.HtmlEncode(message)}</p></body></html>";
		var bodyBytes = Encoding.UTF8.GetBytes(body);
		var header = $"HTTP/1.1 {statusCode} {(statusCode == 200 ? "OK" : "Bad Request")}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {bodyBytes.Length}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n";
		var headerBytes = Encoding.ASCII.GetBytes(header);
		var stream = client.GetStream();
		await stream.WriteAsync(headerBytes, cancellationToken).ConfigureAwait(false);
		await stream.WriteAsync(bodyBytes, cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	public void Dispose()
	{
		try
		{
			listener.Stop();
		}
		catch (SocketException)
		{
			// Ignore; the listener is being torn down.
		}
	}
}
