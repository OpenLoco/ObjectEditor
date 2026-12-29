using Definitions.DTO;
using Definitions.DTO.Identity;
using Gui.Models;
using Gui.Services;
using Microsoft.Extensions.Logging;
using ObjectService;
using ReactiveUI;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net.Http;
using System.Reactive;
using System.Threading.Tasks;

namespace Gui.ViewModels;

public sealed class AccountViewModel : ViewModelBase
{
	readonly ApiClient apiClient;
	readonly ILogger logger;
	readonly IUserDialogs dialogs;
	List<ObjectPackRow>? myObjectPackRows;
	bool showAllObjectPacks;
	bool isEditingPack;
	ObjectPackRow? editingPack;
	string newPackName = string.Empty;
	string? newPackDescription;
	string editPackName = string.Empty;
	string? editPackDescription;
	string newScenarioPackName = string.Empty;
	string? newScenarioPackDescription;
	string? operationError;
	string? statusMessage;
	bool isLoading;

	public AccountViewModel(
		AccountSession session,
		ApiClient apiClient,
		ILogger logger,
		IUserDialogs? dialogs = null)
	{
		Session = session ?? throw new ArgumentNullException(nameof(session));
		this.apiClient = apiClient ?? throw new ArgumentNullException(nameof(apiClient));
		this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
		this.dialogs = dialogs ?? new MessageBoxUserDialogs();

		LoginCommand = ReactiveCommand.CreateFromTask<string>(async provider => { _ = await SignInAsync(provider); });
		LogoutCommand = ReactiveCommand.CreateFromTask(SignOutAsync);
		RefreshCommand = ReactiveCommand.CreateFromTask(ReloadAsync);
		OpenObjectCommand = ReactiveCommand.Create<CloudObjectRow>(row => OpenObjectRequested?.Invoke(this, row.Entry));
		DeleteObjectCommand = ReactiveCommand.CreateFromTask<CloudObjectRow>(DeleteObjectAsync);
		CreateObjectPackCommand = ReactiveCommand.CreateFromTask(CreateObjectPackAsync);
		BeginEditPackCommand = ReactiveCommand.Create<ObjectPackRow>(BeginEditPack);
		SavePackCommand = ReactiveCommand.CreateFromTask(SavePackAsync);
		CancelEditPackCommand = ReactiveCommand.Create(CancelEditPack);
		DeleteObjectPackCommand = ReactiveCommand.CreateFromTask<ObjectPackRow>(DeleteObjectPackAsync);
		CreateScenarioPackCommand = ReactiveCommand.CreateFromTask(CreateScenarioPackAsync);
		DeleteScenarioPackCommand = ReactiveCommand.CreateFromTask<ScenarioPackRow>(DeleteScenarioPackAsync);
		CloseCommand = ReactiveCommand.Create(() => CloseRequested?.Invoke(this, EventArgs.Empty));

		Providers.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(HasProviders));
		MyObjects.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(HasMyObjects));
		ObjectPacks.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(HasObjectPacks));
		ScenarioPacks.CollectionChanged += (_, _) => this.RaisePropertyChanged(nameof(HasScenarioPacks));

		Session.PropertyChanged += OnSessionPropertyChanged;
		InitialLoadTask = ReloadAsync();
	}

	public AccountSession Session { get; }

	public ObservableCollection<DtoExternalProviderDescriptor> Providers { get; } = [];
	public ObservableCollection<CloudObjectRow> MyObjects { get; } = [];
	public ObservableCollection<ObjectPackRow> ObjectPacks { get; } = [];
	public ObservableCollection<ScenarioPackRow> ScenarioPacks { get; } = [];

	public bool HasProviders => Providers.Count > 0;
	public bool HasMyObjects => MyObjects.Count > 0;
	public bool HasObjectPacks => ObjectPacks.Count > 0;
	public bool HasScenarioPacks => ScenarioPacks.Count > 0;

	public Task InitialLoadTask { get; }

	public ReactiveCommand<string, Unit> LoginCommand { get; }
	public ReactiveCommand<Unit, Unit> LogoutCommand { get; }
	public ReactiveCommand<Unit, Unit> RefreshCommand { get; }
	public ReactiveCommand<CloudObjectRow, Unit> OpenObjectCommand { get; }
	public ReactiveCommand<CloudObjectRow, Unit> DeleteObjectCommand { get; }
	public ReactiveCommand<Unit, Unit> CreateObjectPackCommand { get; }
	public ReactiveCommand<ObjectPackRow, Unit> BeginEditPackCommand { get; }
	public ReactiveCommand<Unit, Unit> SavePackCommand { get; }
	public ReactiveCommand<Unit, Unit> CancelEditPackCommand { get; }
	public ReactiveCommand<ObjectPackRow, Unit> DeleteObjectPackCommand { get; }
	public ReactiveCommand<Unit, Unit> CreateScenarioPackCommand { get; }
	public ReactiveCommand<ScenarioPackRow, Unit> DeleteScenarioPackCommand { get; }
	public ReactiveCommand<Unit, Unit> CloseCommand { get; }

	public event EventHandler<DtoObjectEntry>? OpenObjectRequested;
	public event EventHandler? CloseRequested;

	public bool IsLoading
	{
		get => isLoading;
		private set => this.RaiseAndSetIfChanged(ref isLoading, value);
	}

	public string? OperationError
	{
		get => operationError;
		private set
		{
			_ = this.RaiseAndSetIfChanged(ref operationError, value);
			this.RaisePropertyChanged(nameof(HasOperationError));
		}
	}

	public bool HasOperationError => !string.IsNullOrWhiteSpace(OperationError);

	public string? StatusMessage
	{
		get => statusMessage;
		private set
		{
			_ = this.RaiseAndSetIfChanged(ref statusMessage, value);
			this.RaisePropertyChanged(nameof(HasStatusMessage));
		}
	}

	public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

	public bool ShowAllObjectPacks
	{
		get => showAllObjectPacks;
		set
		{
			if (showAllObjectPacks == value)
			{
				return;
			}

			showAllObjectPacks = value;
			this.RaisePropertyChanged();
			_ = ReloadObjectPacksAsync();
		}
	}

	public string NewPackName
	{
		get => newPackName;
		set => this.RaiseAndSetIfChanged(ref newPackName, value);
	}

	public string? NewPackDescription
	{
		get => newPackDescription;
		set => this.RaiseAndSetIfChanged(ref newPackDescription, value);
	}

	public string NewScenarioPackName
	{
		get => newScenarioPackName;
		set => this.RaiseAndSetIfChanged(ref newScenarioPackName, value);
	}

	public string? NewScenarioPackDescription
	{
		get => newScenarioPackDescription;
		set => this.RaiseAndSetIfChanged(ref newScenarioPackDescription, value);
	}

	public bool IsEditingPack
	{
		get => isEditingPack;
		private set => this.RaiseAndSetIfChanged(ref isEditingPack, value);
	}

	public ObjectPackRow? EditingPack
	{
		get => editingPack;
		private set => this.RaiseAndSetIfChanged(ref editingPack, value);
	}

	public string EditPackName
	{
		get => editPackName;
		set => this.RaiseAndSetIfChanged(ref editPackName, value);
	}

	public string? EditPackDescription
	{
		get => editPackDescription;
		set => this.RaiseAndSetIfChanged(ref editPackDescription, value);
	}

	public async Task ReloadAsync()
	{
		IsLoading = true;
		OperationError = null;
		StatusMessage = null;
		try
		{
			await ReloadProvidersAsync();
			if (Session.IsSignedIn)
			{
				await Session.ForceRefreshUserAsync();
				await ReloadSignedInContentAsync();
			}
			else
			{
				MyObjects.Clear();
				ObjectPacks.Clear();
				ScenarioPacks.Clear();
				myObjectPackRows = null;
				CancelEditPack();
			}
		}
		finally
		{
			IsLoading = false;
		}
	}

	async Task ReloadProvidersAsync()
	{
		try
		{
			var providers = await apiClient.GetExternalProvidersAsync();
			Replace(Providers, providers.OrderBy(p => p.Provider, StringComparer.OrdinalIgnoreCase));
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			logger.LogWarning("Unable to load external sign-in providers. Reason: {Reason}", ex.Message);
			Providers.Clear();
			OperationError = FriendlyError(ex, "Unable to load sign-in providers from the Object Service.");
		}
	}

	async Task ReloadSignedInContentAsync()
	{
		try
		{
			var objects = await apiClient.ListMineObjectsAsync();
			Replace(MyObjects, objects
				.OrderByDescending(o => o.UploadedDate)
				.ThenBy(o => o.DisplayName, StringComparer.OrdinalIgnoreCase)
				.Select(o => new CloudObjectRow(o)));
			Session.SetOwnedObjectIds(objects.Select(o => o.Id));
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, "Unable to load your cloud objects.");
		}

		await ReloadObjectPacksAsync();
		await ReloadScenarioPacksAsync();
	}

	async Task ReloadObjectPacksAsync()
	{
		if (!Session.IsSignedIn)
		{
			ObjectPacks.Clear();
			myObjectPackRows = null;
			return;
		}

		try
		{
			var ownPacks = (await apiClient.ListMyObjectPacksAsync())
				.OrderByDescending(p => p.UploadedDate)
				.ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
				.ToList();
			var ownIds = ownPacks.Select(p => p.Id).ToHashSet();
			myObjectPackRows = [.. ownPacks.Select(p => new ObjectPackRow(p, isOwnedByMe: true, canModify: true))];

			if (ShowAllObjectPacks && Session.CanModifyObjectPacks)
			{
				var allPacks = (await apiClient.ListObjectPackEntriesAsync())
					.OrderByDescending(p => p.UploadedDate)
					.ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
					.Select(p => new ObjectPackRow(p, ownIds.Contains(p.Id), canModify: true));
				Replace(ObjectPacks, allPacks);
			}
			else
			{
				Replace(ObjectPacks, myObjectPackRows);
			}
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, "Unable to load your object packs.");
		}
	}

	async Task ReloadScenarioPacksAsync()
	{
		if (!Session.IsSignedIn)
		{
			ScenarioPacks.Clear();
			return;
		}

		try
		{
			var ownPacks = (await apiClient.ListMyScenarioPacksAsync())
				.OrderByDescending(p => p.UploadedDate)
				.ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
				.Select(p => new ScenarioPackRow(p, isOwnedByMe: true, canModify: true));
			Replace(ScenarioPacks, ownPacks);
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, "Unable to load your scenario packs.");
		}
	}

	public async Task<bool> SignInAsync(string providerKey)
	{
		if (Session.IsBusy)
		{
			return false;
		}

		OperationError = null;
		StatusMessage = null;
		var signedIn = await Session.LoginAsync(providerKey);
		if (signedIn)
		{
			await ReloadAsync();
			StatusMessage = $"Signed in as {Session.DisplayName}.";
		}

		return signedIn;
	}

	public async Task SignOutAsync()
	{
		await Session.LogoutAsync();
		OperationError = null;
		StatusMessage = "Signed out. You are back in guest mode.";
		await ReloadAsync();
		StatusMessage = "Signed out. You are back in guest mode.";
	}

	public async Task DeleteObjectAsync(CloudObjectRow row)
	{
		if (!Session.IsSignedIn)
		{
			return;
		}

		if (!await dialogs.ConfirmAsync("Delete cloud object", $"Delete '{row.Title}' from the Object Service? The object will be marked unavailable and its files moved to the server's Removed folder.\n\nThis cannot be undone from the editor."))
		{
			return;
		}

		OperationError = null;
		StatusMessage = null;
		try
		{
			_ = await apiClient.DeleteObjectAsync(row.Id);
			_ = MyObjects.Remove(row);
			await Session.RefreshOwnedObjectsAsync();
			StatusMessage = $"Deleted cloud object '{row.Title}'.";
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, $"Unable to delete '{row.Title}'.");
		}
	}

	public async Task CreateObjectPackAsync()
	{
		if (!Session.IsSignedIn)
		{
			OperationError = "Sign in to create object packs.";
			return;
		}

		var name = NewPackName?.Trim();
		if (string.IsNullOrWhiteSpace(name))
		{
			OperationError = "Object pack name is required.";
			return;
		}

		OperationError = null;
		StatusMessage = null;
		try
		{
			var request = new DtoItemPackDescriptor<DtoObjectEntry>(
				default,
				name,
				string.IsNullOrWhiteSpace(NewPackDescription) ? null : NewPackDescription!.Trim(),
				null,
				null,
				DateOnly.FromDateTime(DateTime.UtcNow),
				[],
				[],
				[],
				null);
			_ = await apiClient.CreateObjectPackAsync(request);
			NewPackName = string.Empty;
			NewPackDescription = null;
			await ReloadObjectPacksAsync();
			StatusMessage = $"Created object pack '{name}'.";
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, "Unable to create the object pack.");
		}
	}

	public void BeginEditPack(ObjectPackRow row)
	{
		if (!row.CanModify)
		{
			return;
		}

		EditingPack = row;
		EditPackName = row.Name;
		EditPackDescription = row.DescriptionText == "(no description)" ? null : row.Entry.Description;
		IsEditingPack = true;
		OperationError = null;
		StatusMessage = null;
	}

	void CancelEditPack()
	{
		EditingPack = null;
		EditPackName = string.Empty;
		EditPackDescription = null;
		IsEditingPack = false;
	}

	public async Task SavePackAsync()
	{
		if (EditingPack is null)
		{
			return;
		}

		var name = EditPackName?.Trim();
		if (string.IsNullOrWhiteSpace(name))
		{
			OperationError = "Object pack name is required.";
			return;
		}

		OperationError = null;
		StatusMessage = null;
		try
		{
			var descriptor = await apiClient.GetObjectPackDescriptorAsync(EditingPack.Id);
			if (descriptor is null)
			{
				OperationError = "Object pack not found.";
				CancelEditPack();
				await ReloadObjectPacksAsync();
				return;
			}

			var request = new DtoObjectPackDescriptor(
				descriptor.Id,
				name,
				string.IsNullOrWhiteSpace(EditPackDescription) ? null : EditPackDescription!.Trim(),
				descriptor.CreatedDate,
				descriptor.ModifiedDate,
				descriptor.UploadedDate,
				descriptor.Licence,
				descriptor.Authors,
				descriptor.Tags,
				descriptor.Objects);
			var updated = await apiClient.UpdateObjectPackAsync(request);
			if (updated is null)
			{
				OperationError = "Object pack not found.";
			}
			else
			{
				StatusMessage = $"Updated object pack '{updated.Name}'.";
			}

			CancelEditPack();
			await ReloadObjectPacksAsync();
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, "Unable to update the object pack.");
		}
	}

	public async Task DeleteObjectPackAsync(ObjectPackRow row)
	{
		if (!row.CanModify)
		{
			return;
		}

		if (!await dialogs.ConfirmAsync("Delete object pack", $"Delete object pack '{row.Name}'?"))
		{
			return;
		}

		OperationError = null;
		StatusMessage = null;
		try
		{
			_ = await apiClient.DeleteObjectPackAsync(row.Id);
			CancelEditPack();
			await ReloadObjectPacksAsync();
			StatusMessage = $"Deleted object pack '{row.Name}'.";
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, $"Unable to delete object pack '{row.Name}'.");
		}
	}

	public async Task CreateScenarioPackAsync()
	{
		if (!Session.IsSignedIn)
		{
			OperationError = "Sign in to create scenario packs.";
			return;
		}

		var name = NewScenarioPackName?.Trim();
		if (string.IsNullOrWhiteSpace(name))
		{
			OperationError = "Scenario pack name is required.";
			return;
		}

		OperationError = null;
		StatusMessage = null;
		try
		{
			var request = new DtoItemPackDescriptor<DtoScenarioEntry>(
				default,
				name,
				string.IsNullOrWhiteSpace(NewScenarioPackDescription) ? null : NewScenarioPackDescription!.Trim(),
				null,
				null,
				DateOnly.FromDateTime(DateTime.UtcNow),
				[],
				[],
				[],
				null);
			_ = await apiClient.CreateScenarioPackAsync(request);
			NewScenarioPackName = string.Empty;
			NewScenarioPackDescription = null;
			await ReloadScenarioPacksAsync();
			StatusMessage = $"Created scenario pack '{name}'.";
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, "Unable to create the scenario pack.");
		}
	}

	public async Task DeleteScenarioPackAsync(ScenarioPackRow row)
	{
		if (!row.CanModify || !Session.IsSignedIn)
		{
			return;
		}

		if (!await dialogs.ConfirmAsync("Delete scenario pack", $"Delete scenario pack '{row.Name}'?"))
		{
			return;
		}

		OperationError = null;
		StatusMessage = null;
		try
		{
			_ = await apiClient.DeleteScenarioPackAsync(row.Id);
			await ReloadScenarioPacksAsync();
			StatusMessage = $"Deleted scenario pack '{row.Name}'.";
		}
		catch (Exception ex) when (ex is ObjectServiceApiException or HttpRequestException or TaskCanceledException)
		{
			HandleApiFailure(ex, $"Unable to delete scenario pack '{row.Name}'.");
		}
	}

	void HandleApiFailure(Exception ex, string fallbackMessage)
	{
		if (ex is ObjectServiceApiException apiException)
		{
			if (apiException.IsUnauthorized)
			{
				Session.HandleUnauthorized();
				OperationError = Session.ErrorMessage ?? "You must sign in to perform this action.";
				return;
			}

			if (apiException.IsForbidden)
			{
				OperationError = string.IsNullOrWhiteSpace(apiException.Message)
					? "You do not have permission to perform this action."
					: apiException.Message;
				return;
			}

			if (apiException.IsNotFound)
			{
				OperationError = string.IsNullOrWhiteSpace(apiException.Message) ? "The requested item was not found." : apiException.Message;
				return;
			}

			OperationError = string.IsNullOrWhiteSpace(apiException.Message) ? fallbackMessage : apiException.Message;
			return;
		}

		if (ex is HttpRequestException or TaskCanceledException)
		{
			OperationError = $"{fallbackMessage} Check your connection to the Object Service.";
			return;
		}

		OperationError = fallbackMessage;
	}

	static string FriendlyError(Exception ex, string fallbackMessage)
		=> ex is ObjectServiceApiException apiException && !string.IsNullOrWhiteSpace(apiException.Message)
			? apiException.Message
			: fallbackMessage;

	void OnSessionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(AccountSession.IsSignedIn) or nameof(AccountSession.StateVersion) or null)
		{
			this.RaisePropertyChanged(nameof(Session));
		}
	}

	static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> source)
	{
		target.Clear();
		foreach (var item in source)
		{
			target.Add(item);
		}
	}
}
