using DynamicData.Binding;
using Gui.Models;
using ReactiveUI;
using ReactiveUI.Fody.Helpers;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Linq;
using System.Threading.Tasks;

namespace Gui.ViewModels;

public class TabViewPageViewModel : ViewModelBase
{
	readonly ObservableAsPropertyHelper<bool> openInNewTabIsVisible;

	public ObservableCollection<IFileViewModel> Documents { get; }

	[Reactive]
	public bool OpenInNewTab { get; set; }

	public bool OpenInNewTabIsVisible => openInNewTabIsVisible.Value;

	[Reactive]
	public IFileViewModel? SelectedDocument { get; set; }

	public ReactiveCommand<IFileViewModel, Unit> RemoveTabCommand { get; }

	public ReactiveCommand<Unit, Unit> CloseAllTabsCommand { get; }

	public ReactiveCommand<IFileViewModel, Unit> CloseOtherTabsCommand { get; }

	public TabViewPageViewModel()
	{
		Documents = [];
		RemoveTabCommand = ReactiveCommand.Create<IFileViewModel>(RemoveDocument);
		CloseAllTabsCommand = ReactiveCommand.Create(ClearDocuments);
		CloseOtherTabsCommand = ReactiveCommand.Create<IFileViewModel>(ClearDocumentsExcept);

		openInNewTabIsVisible = Documents.ToObservableChangeSet()
			.Select(_ => Documents.Count > 0)
			.ToProperty(this, o => o.OpenInNewTabIsVisible);
	}

	public async Task ReloadAllAsync()
	{
		foreach (var model in Documents)
		{
			_ = await model.ReloadCommand.Execute();
		}
	}

	public void AddDocument(IFileViewModel model)
	{
		if (OpenInNewTab)
		{
			// Paths are not guaranteed to be unique: "Save As" can retarget a tab onto a file that is
			// already open, so use FirstOrDefault rather than SingleOrDefault.
			var existing = Documents.FirstOrDefault(x => x.CurrentFile.FileName == model.CurrentFile.FileName);
			if (existing != null)
			{
				SelectedDocument = existing;
				return;
			}
		}
		else
		{
			ClearDocuments();
		}

		Documents.Add(model);
		SelectedDocument = model;

		model.DocumentRetargeted += OnDocumentRetargeted;
	}

	void OnDocumentRetargeted(object? sender, IFileViewModel document)
		=> ResolveDuplicateFile(document);

	/// <summary>
	/// Called when a document has been retargeted onto a different file (for example by "Save As").
	/// If another tab already holds that file, the retargeted tab is closed so the same file is not
	/// open twice; the existing tab is selected instead.
	/// </summary>
	public void ResolveDuplicateFile(IFileViewModel retargeted)
	{
		var duplicate = Documents.FirstOrDefault(x => !ReferenceEquals(x, retargeted) && x.CurrentFile.FileName == retargeted.CurrentFile.FileName);
		if (duplicate == null)
		{
			return;
		}

		RemoveDocument(retargeted);
		SelectedDocument = duplicate;
	}

	void RemoveDocument(IFileViewModel tabToRemove)
	{
		tabToRemove.DocumentRetargeted -= OnDocumentRetargeted;
		DisposeDocument(tabToRemove);
		_ = Documents.Remove(tabToRemove);
	}

	void ClearDocuments()
	{
		foreach (var document in Documents.ToList())
		{
			document.DocumentRetargeted -= OnDocumentRetargeted;
			DisposeDocument(document);
		}

		Documents.Clear();
	}

	void ClearDocumentsExcept(IFileViewModel tabToKeep)
	{
		foreach (var document in Documents.Where(document => !ReferenceEquals(document, tabToKeep)).ToList())
		{
			document.DocumentRetargeted -= OnDocumentRetargeted;
			DisposeDocument(document);
		}

		Documents.Clear();
		Documents.Add(tabToKeep);
	}

	static void DisposeDocument(IFileViewModel model)
		=> (model as IDisposable)?.Dispose();

	public bool DocumentExistsWithFile(FileSystemItem fsi)
		=> Documents.Any(x => x.CurrentFile == fsi);
}
