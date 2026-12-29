using Common;
using Definitions.DTO;
using Definitions.Web;
using Microsoft.Extensions.Logging;
using System.Net;

namespace ObjectService;

public partial class ApiClient
{
	readonly object clientLock = new();
	readonly string userAgent;
	readonly string applicationVersion;
	readonly IApiSessionProvider? sessionProvider;
	readonly Func<HttpMessageHandler>? handlerFactory;
	HttpClient webClient;

	public HttpClient WebClient
	{
		get
		{
			lock (clientLock)
			{
				return webClient;
			}
		}
	}

	public ILogger Logger { get; } = null!;

	public CookieContainer CookieContainer { get; private set; }

	public string ServerAddress { get; private set; } = string.Empty;

	public ApiClient(
		string serverAddress,
		ILogger logger,
		string userAgent,
		IApiSessionProvider? sessionProvider = null,
		Func<HttpMessageHandler>? handlerFactory = null)
	{
		ArgumentNullException.ThrowIfNullOrWhiteSpace(serverAddress);
		ArgumentNullException.ThrowIfNull(logger);
		ArgumentNullException.ThrowIfNullOrWhiteSpace(userAgent);

		Logger = logger;
		this.userAgent = userAgent;
		this.sessionProvider = sessionProvider;
		this.handlerFactory = handlerFactory;
		applicationVersion = VersionHelpers.GetCurrentAppVersion().ToString();
		CookieContainer = new CookieContainer();
		ServerAddress = serverAddress;
		webClient = CreateHttpClient(serverAddress);
	}

	/// <summary>
	/// Switches the target server and rebuilds the underlying client (HttpClient's BaseAddress is
	/// immutable once a request has been sent). Callers are responsible for clearing any session that
	/// belongs to the previous server.
	/// </summary>
	public void SetServerAddress(string serverAddress)
	{
		ArgumentNullException.ThrowIfNullOrWhiteSpace(serverAddress);
		lock (clientLock)
		{
			var previous = webClient;
			ServerAddress = serverAddress;
			CookieContainer = new CookieContainer();
			webClient = CreateHttpClient(serverAddress);
			previous.Dispose();
		}
	}

	HttpClient CreateHttpClient(string serverAddress)
	{
		var inner = CreateInnerHandler();
		HttpMessageHandler handler = inner;
		if (sessionProvider is not null)
		{
			var bearer = new BearerTokenHandler(sessionProvider) { InnerHandler = inner };
			handler = bearer;
		}

		var client = new HttpClient(handler);
		ConfigureClient(client, serverAddress);
		return client;
	}

	HttpClient CreateAnonymousHttpClient()
	{
		var client = new HttpClient(CreateInnerHandler());
		ConfigureClient(client, ServerAddress);
		return client;
	}

	HttpMessageHandler CreateInnerHandler()
		=> handlerFactory is not null
			? handlerFactory()
			: new HttpClientHandler { CookieContainer = CookieContainer };

	void ConfigureClient(HttpClient client, string serverAddress)
	{
		if (Uri.TryCreate(serverAddress, UriKind.Absolute, out var serverUri))
		{
			client.BaseAddress = serverUri;
			client.DefaultRequestHeaders.UserAgent.ParseAdd($"{userAgent}/{applicationVersion}");
			Logger.LogInformation("Successfully registered object service with address \"{ServerUri}\"", serverUri);
		}
		else
		{
			Logger.LogError("Unable to parse object service address \"{ServerAddress}\". Online functionality will not work until the address is corrected and the editor is restarted.", serverAddress);
		}
	}

	public async Task<IEnumerable<T>> GetListAsync<T>(ApiEndpointGroup endpointGroup)
		=> await Client.GetListAsync<T>(WebClient, endpointGroup, Logger);

	public async Task<IEnumerable<DtoObjectEntry>> GetObjectListAsync()
		=> await Client.GetObjectListAsync(WebClient, Logger);

	public async Task<DtoServerStatus?> GetServerStatusAsync()
		=> await Client.GetServerStatusAsync(WebClient, Logger);

	public async Task<DtoObjectPostResponse?> GetObjectAsync(UniqueObjectId id)
		=> await Client.GetObjectAsync(WebClient, id, Logger);

	public async Task<DtoObjectPostResponse?> UpdateObjectAsync(UniqueObjectId id, DtoObjectPostResponse request)
		=> await Client.UpdateObjectAsync(WebClient, id, request, Logger);

	public async Task<byte[]?> GetObjectFileAsync(UniqueObjectId id)
		=> await Client.GetObjectFileAsync(WebClient, id, Logger);

	public async Task<byte[]?> GetScenarioFileAsync(UniqueObjectId id)
		=> await Client.GetScenarioFileAsync(WebClient, id, Logger);

	public async Task<byte[]?> GetScenarioPackFileAsync(UniqueObjectId id)
		=> await Client.GetScenarioPackFileAsync(WebClient, id, Logger);

	public async Task<byte[]?> GetObjectPackFileAsync(UniqueObjectId id)
		=> await Client.GetObjectPackFileAsync(WebClient, id, Logger);

	public async Task<DtoObjectPostResponse?> UploadDatFileAsync(string filename, byte[] datFileBytes, DateOnly creationDate, DateOnly modifiedDate)
		=> await Client.UploadDatFileAsync(WebClient, filename, datFileBytes, creationDate, modifiedDate, Logger);

	public async Task<DtoObjectMissingEntry?> AddMissingObjectAsync(DtoObjectMissingPost entry)
		=> await Client.AddMissingObjectAsync(WebClient, entry, Logger);

	public async Task<IEnumerable<DtoLicenceEntry>> GetLicencesAsync()
		=> await Client.GetLicencesAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoAuthorEntry>> GetAuthorsAsync()
		=> await Client.GetAuthorsAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoTagEntry>> GetTagsAsync()
		=> await Client.GetTagsAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoItemPackEntry>> GetObjectPacksAsync()
		=> await Client.GetObjectPacksAsync(WebClient, Logger);

	public async Task<DtoItemPackDescriptor<DtoObjectEntry>?> GetObjectPackAsync(UniqueObjectId id)
		=> await Client.GetObjectPackAsync(WebClient, id, Logger);

	public async Task<IEnumerable<DtoScenarioListEntry>> GetScenariosAsync()
		=> await Client.GetScenariosAsync(WebClient, Logger);

	public async Task<DtoScenarioDescriptor?> GetScenarioAsync(UniqueObjectId id)
		=> await Client.GetScenarioAsync(WebClient, id, Logger);

	public async Task<IEnumerable<DtoItemPackEntry>> GetScenarioPacksAsync()
		=> await Client.GetScenarioPacksAsync(WebClient, Logger);

	public async Task<DtoItemPackDescriptor<DtoScenarioEntry>?> GetScenarioPackAsync(UniqueObjectId id)
		=> await Client.GetScenarioPackAsync(WebClient, id, Logger);

	public async Task<IEnumerable<DtoObjectMissingEntry>> GetMissingObjectsAsync()
		=> await Client.GetMissingObjectsAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoMusicListEntry>> GetMusicListEntriesAsync()
		=> await Client.GetMusicListEntriesAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoSoundEffectListEntry>> GetSoundEffectListEntriesAsync()
		=> await Client.GetSoundEffectListEntriesAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoTutorialListEntry>> GetTutorialListEntriesAsync()
		=> await Client.GetTutorialListEntriesAsync(WebClient, Logger);

	public async Task<IEnumerable<DtoGraphicsListEntry>> GetGraphicsListEntriesAsync()
		=> await Client.GetGraphicsListEntriesAsync(WebClient, Logger);
}
