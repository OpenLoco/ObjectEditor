using Avalonia.Controls;
using Avalonia.Headless.NUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Definitions.DTO;
using Definitions.DTO.Identity;
using Definitions.Web;
using Gui.Services;
using Gui.ViewModels;
using Gui.Views;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;
using ObjectService;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace Tests.Account;

[TestFixture]
public class AccountViewModelHeadlessTests
{
	const string Server = "https://objects.example.test/";
	readonly List<string> tempFiles = [];

	string TempFile()
	{
		var path = Path.Combine(Path.GetTempPath(), $"objecteditor-session-{Guid.NewGuid():N}.session");
		tempFiles.Add(path);
		return path;
	}

	[TearDown]
	public void TearDown()
	{
		foreach (var path in tempFiles)
		{
			if (File.Exists(path))
			{
				File.Delete(path);
			}
		}

		tempFiles.Clear();
	}

	(AccountSession Session, ApiClient Client, ProtectedSessionStore Store) CreateSession(
		SharedTestHttpMessageHandler handler,
		DtoCurrentUser? user = null)
	{
		var path = TempFile();
		var store = new ProtectedSessionStore(path, new PassthroughSecretProtector());
		if (user is not null)
		{
			_ = store.Save(new StoredAccountSession(Server, user, "Bearer", "token", "refresh", DateTimeOffset.UtcNow.AddMinutes(30)));
		}

		var session = new AccountSession(Server, NullLogger.Instance, store);
		var client = new ApiClient(Server, NullLogger.Instance, "ObjectEditor", session, () => handler);
		session.AttachApiClient(client);
		session.Restore();
		return (session, client, store);
	}

	static T FindNamed<T>(Window window, string name) where T : Control
		=> window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

	[AvaloniaTest]
	public async Task GuestAccountWindow_ShowsSignInProvidersAndGuestState()
	{
		var handler = new SharedTestHttpMessageHandler((request, _) =>
			request.RequestUri!.AbsolutePath == "/v2/identity/external/providers"
				? SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider, AccountTestData.TestProvider })
				: SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri.AbsolutePath));
		var (session, client, _) = CreateSession(handler);
		var vm = new AccountViewModel(session, client, NullLogger.Instance, new FakeUserDialogs());

		await vm.InitialLoadTask;
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.Session.IsGuest, Is.True);
		Assert.That(vm.Session.AccountButtonText, Is.EqualTo("Guest"));
		Assert.That(vm.Session.StatusText, Does.Contain("guest"));
		Assert.That(vm.Providers.Select(p => p.Provider), Is.EqualTo(new[] { "discord", "test" }));
		Assert.That(vm.HasProviders, Is.True);
		Assert.That(vm.MyObjects, Is.Empty);
		Assert.That(vm.ObjectPacks, Is.Empty);

		var window = new AccountWindow { DataContext = vm };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		Assert.That(FindNamed<Border>(window, "GuestSignInPanel").IsVisible, Is.True);
		Assert.That(FindNamed<Border>(window, "SignedInOverviewPanel").IsVisible, Is.False);
		Assert.That(FindNamed<TabControl>(window, "CloudManagementTabs").IsVisible, Is.False);
		Assert.That(FindNamed<TextBlock>(window, "AccountStatusText").Text, Does.Contain("guest"));
		Assert.That(window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Continue with Discord"), Is.True);

		window.Close();
	}

	[AvaloniaTest]
	public async Task SignedInAccountWindow_ShowsCloudContentAndPermissionAwareControls()
	{
		var user = AccountTestData.User(1, "alice");
		var handler = new SharedTestHttpMessageHandler((request, _) =>
		{
			return request.RequestUri!.AbsolutePath switch
			{
				"/v2/identity/external/providers" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider }),
				"/v2/identity/manage/me" => SharedTestHttpMessageHandler.Json(user),
				"/v2/objects/mine" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.ObjectEntry(100, "My Cloud Object") }),
				"/v2/me/objectpacks" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.ObjectPackEntry(200, "My Object Pack") }),
				"/v2/me/scenariopacks" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.ScenarioPackEntry(300, "My Scenario Pack") }),
				_ => SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri.AbsolutePath),
			};
		});
		var (session, client, _) = CreateSession(handler, user);
		var vm = new AccountViewModel(session, client, NullLogger.Instance, new FakeUserDialogs());

		await vm.InitialLoadTask;
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.Session.IsSignedIn, Is.True);
		Assert.That(vm.Session.DisplayName, Is.EqualTo("alice"));
		Assert.That(vm.Session.AccountButtonText, Is.EqualTo("alice"));
		Assert.That(vm.Session.SessionExpiryText, Does.Contain("expires"));
		Assert.That(vm.MyObjects.Select(o => o.Title), Is.EqualTo(new[] { "My Cloud Object" }));
		Assert.That(vm.ObjectPacks.Select(p => p.Name), Is.EqualTo(new[] { "My Object Pack" }));
		Assert.That(vm.ObjectPacks.Single().CanModify, Is.True);
		Assert.That(vm.ScenarioPacks.Select(p => p.Name), Is.EqualTo(new[] { "My Scenario Pack" }));
		Assert.That(vm.Session.OwnedObjectIds, Does.Contain(100UL));

		var window = new AccountWindow { DataContext = vm };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		Assert.That(FindNamed<Border>(window, "GuestSignInPanel").IsVisible, Is.False);
		Assert.That(FindNamed<Border>(window, "SignedInOverviewPanel").IsVisible, Is.True);
		var tabs = FindNamed<TabControl>(window, "CloudManagementTabs");
		Assert.That(tabs.IsVisible, Is.True);
		tabs.SelectedIndex = 1;
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();
		Assert.That(FindNamed<CheckBox>(window, "ShowAllPacksCheckBox").IsVisible, Is.False, "regular users cannot browse the shared pack catalogue");
		Assert.That(FindNamed<Button>(window, "CreateObjectPackButton").IsEnabled, Is.True, "any signed-in user can create their own packs");

		await vm.SignOutAsync();
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.Session.IsGuest, Is.True);
		Assert.That(vm.Session.AccountButtonText, Is.EqualTo("Guest"));
		Assert.That(vm.MyObjects, Is.Empty);
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();
		Assert.That(FindNamed<Border>(window, "GuestSignInPanel").IsVisible, Is.True);
		Assert.That(FindNamed<TabControl>(window, "CloudManagementTabs").IsVisible, Is.False);

		window.Close();
	}

	[AvaloniaTest]
	public async Task AdminAccountWindow_ShowsAllPacksControl()
	{
		var user = AccountTestData.User(1, "admin", roles: ["Admin"]);
		var handler = new SharedTestHttpMessageHandler((request, _) =>
		{
			return request.RequestUri!.AbsolutePath switch
			{
				"/v2/identity/external/providers" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider }),
				"/v2/identity/manage/me" => SharedTestHttpMessageHandler.Json(user),
				"/v2/objects/mine" => SharedTestHttpMessageHandler.Json(Array.Empty<DtoObjectEntry>()),
				"/v2/me/objectpacks" => SharedTestHttpMessageHandler.Json(Array.Empty<DtoObjectPackListEntry>()),
				"/v2/me/scenariopacks" => SharedTestHttpMessageHandler.Json(Array.Empty<DtoScenarioPackListEntry>()),
				_ => SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri.AbsolutePath),
			};
		});
		var (session, client, _) = CreateSession(handler, user);
		var vm = new AccountViewModel(session, client, NullLogger.Instance, new FakeUserDialogs());

		await vm.InitialLoadTask;
		Dispatcher.UIThread.RunJobs();

		var window = new AccountWindow { DataContext = vm };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		Assert.That(vm.Session.IsAdmin, Is.True);
		Assert.That(vm.Session.CanModifyObjectPacks, Is.True);
		var tabs = FindNamed<TabControl>(window, "CloudManagementTabs");
		tabs.SelectedIndex = 1;
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();
		Assert.That(FindNamed<CheckBox>(window, "ShowAllPacksCheckBox").IsVisible, Is.True);

		window.Close();
	}

	[AvaloniaTest]
	public async Task AccountWindow_ShowsSessionErrorMessageBanner()
	{
		var handler = new SharedTestHttpMessageHandler((_, _) =>
			SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider }));
		var (session, client, _) = CreateSession(handler);
		var vm = new AccountViewModel(session, client, NullLogger.Instance, new FakeUserDialogs());
		await vm.InitialLoadTask;

		session.SetError("Sign-in was cancelled.");
		Dispatcher.UIThread.RunJobs();

		var window = new AccountWindow { DataContext = vm };
		window.Show();
		window.UpdateLayout();
		Dispatcher.UIThread.RunJobs();

		var banner = FindNamed<Border>(window, "AccountErrorBanner");
		Assert.That(banner.IsVisible, Is.True);
		Assert.That(banner.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == "Sign-in was cancelled."), Is.True);
		Assert.That(session.HasError, Is.True);

		window.Close();
	}

	[AvaloniaTest]
	public async Task DeleteOwnedCloudObject_ConfirmsCallsApiAndUpdatesLists()
	{
		var user = AccountTestData.User(1, "owner");
		var deleted = false;
		var handler = new SharedTestHttpMessageHandler((request, _) =>
		{
			return request.RequestUri!.AbsolutePath switch
			{
				"/v2/identity/external/providers" => SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider }),
				"/v2/identity/manage/me" => SharedTestHttpMessageHandler.Json(user),
				"/v2/objects/mine" => SharedTestHttpMessageHandler.Json(deleted ? Array.Empty<DtoObjectEntry>() : new[] { AccountTestData.ObjectEntry(100, "Delete Me") }),
				"/v2/me/objectpacks" => SharedTestHttpMessageHandler.Json(Array.Empty<DtoObjectPackListEntry>()),
				"/v2/me/scenariopacks" => SharedTestHttpMessageHandler.Json(Array.Empty<DtoScenarioPackListEntry>()),
				"/v2/objects/100" when request.Method == HttpMethod.Delete => DeleteResponse(),
				_ => SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, request.RequestUri.AbsolutePath),
			};

			HttpResponseMessage DeleteResponse()
			{
				deleted = true;
				return SharedTestHttpMessageHandler.Empty(HttpStatusCode.OK);
			}
		});
		var (session, client, _) = CreateSession(handler, user);
		var dialogs = new FakeUserDialogs(confirmResult: true);
		var vm = new AccountViewModel(session, client, NullLogger.Instance, dialogs);
		await vm.InitialLoadTask;

		await vm.DeleteObjectAsync(vm.MyObjects.Single());
		Dispatcher.UIThread.RunJobs();

		Assert.That(dialogs.ConfirmCalls, Is.EqualTo(1));
		Assert.That(vm.MyObjects, Is.Empty);
		Assert.That(vm.Session.OwnedObjectIds, Is.Empty);
		Assert.That(handler.Requests.Any(r => r.Method == HttpMethod.Delete && r.Uri!.AbsolutePath == "/v2/objects/100"), Is.True);
		Assert.That(vm.StatusMessage, Does.Contain("Delete Me"));
	}

	[AvaloniaTest]
	public async Task ObjectPack_CreateEditAndDelete_UseApiAndRefreshList()
	{
		var user = AccountTestData.User(1, "packowner");
		var packs = new List<DtoObjectPackListEntry>();
		var handler = new SharedTestHttpMessageHandler((request, body) =>
		{
			var path = request.RequestUri!.AbsolutePath;
			if (request.Method == HttpMethod.Get && path == "/v2/identity/external/providers") return SharedTestHttpMessageHandler.Json(new[] { AccountTestData.DiscordProvider });
			if (request.Method == HttpMethod.Get && path == "/v2/identity/manage/me") return SharedTestHttpMessageHandler.Json(user);
			if (request.Method == HttpMethod.Get && path == "/v2/objects/mine") return SharedTestHttpMessageHandler.Json(Array.Empty<DtoObjectEntry>());
			if (request.Method == HttpMethod.Get && path == "/v2/me/objectpacks") return SharedTestHttpMessageHandler.Json(packs.ToArray());
			if (request.Method == HttpMethod.Get && path == "/v2/me/scenariopacks") return SharedTestHttpMessageHandler.Json(Array.Empty<DtoScenarioPackListEntry>());
			if (request.Method == HttpMethod.Post && path == "/v2/objectpacks") return CreatePack();
			if (request.Method == HttpMethod.Get && path == "/v2/objectpacks/200/descriptor") return SharedTestHttpMessageHandler.Json(new DtoObjectPackDescriptor(200, "Created Pack", "desc", null, null, new DateOnly(2026, 1, 3), null, [], [], []));
			if (request.Method == HttpMethod.Put && path == "/v2/objectpacks/200") return UpdatePack();
			if (request.Method == HttpMethod.Delete && path == "/v2/objectpacks/200") return DeletePack();
			return SharedTestHttpMessageHandler.Problem(HttpStatusCode.NotFound, path);

			HttpResponseMessage CreatePack()
			{
				var entry = AccountTestData.ObjectPackEntry(200, "Created Pack");
				packs = [entry];
				return SharedTestHttpMessageHandler.Json(entry, HttpStatusCode.Created);
			}

			HttpResponseMessage UpdatePack()
			{
				var entry = AccountTestData.ObjectPackEntry(200, "Renamed Pack");
				packs = [entry];
				return SharedTestHttpMessageHandler.Json(new DtoObjectPackDescriptor(200, "Renamed Pack", "new desc", null, null, new DateOnly(2026, 1, 3), null, [], [], []));
			}

			HttpResponseMessage DeletePack()
			{
				packs = [];
				return SharedTestHttpMessageHandler.Empty(HttpStatusCode.OK);
			}
		});
		var (session, client, _) = CreateSession(handler, user);
		var dialogs = new FakeUserDialogs(confirmResult: true);
		var vm = new AccountViewModel(session, client, NullLogger.Instance, dialogs);
		await vm.InitialLoadTask;

		vm.NewPackName = "Created Pack";
		vm.NewPackDescription = "desc";
		await vm.CreateObjectPackAsync();
		Assert.That(vm.ObjectPacks.Select(p => p.Name), Is.EqualTo(new[] { "Created Pack" }));

		vm.BeginEditPack(vm.ObjectPacks.Single());
		Assert.That(vm.IsEditingPack, Is.True);
		vm.EditPackName = "Renamed Pack";
		vm.EditPackDescription = "new desc";
		await vm.SavePackAsync();
		Assert.That(vm.IsEditingPack, Is.False);
		Assert.That(vm.ObjectPacks.Select(p => p.Name), Is.EqualTo(new[] { "Renamed Pack" }));

		await vm.DeleteObjectPackAsync(vm.ObjectPacks.Single());
		Assert.That(vm.ObjectPacks, Is.Empty);
		Assert.That(dialogs.ConfirmCalls, Is.EqualTo(1));
		Assert.That(handler.Requests.Any(r => r.Method == HttpMethod.Post && r.Uri!.AbsolutePath == "/v2/objectpacks"), Is.True);
		Assert.That(handler.Requests.Any(r => r.Method == HttpMethod.Put && r.Uri!.AbsolutePath == "/v2/objectpacks/200"), Is.True);
		Assert.That(handler.Requests.Any(r => r.Method == HttpMethod.Delete && r.Uri!.AbsolutePath == "/v2/objectpacks/200"), Is.True);
	}
}
