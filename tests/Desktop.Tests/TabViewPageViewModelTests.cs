using Gui.Models;
using Gui.ViewModels;
using NUnit.Framework;
using ReactiveUI;
using System;
using System.Reactive;

namespace Tests;

[TestFixture]
public class TabViewPageViewModelTests
{
	sealed class FakeFileViewModel(FileSystemItem currentFile) : IFileViewModel
	{
		public ReactiveCommand<Unit, Unit> ReloadCommand { get; init; } = ReactiveCommand.Create(() => { });
		public ReactiveCommand<Unit, Unit> SaveCommand { get; init; } = ReactiveCommand.Create(() => { });
		public ReactiveCommand<Unit, Unit> SaveAsCommand { get; init; } = ReactiveCommand.Create(() => { });
		public ReactiveCommand<Unit, Unit> DeleteLocalFileCommand { get; init; } = ReactiveCommand.Create(() => { });

		public event EventHandler<IFileViewModel>? DocumentRetargeted;

		public bool SaveIsVisible { get; set; } = true;
		public bool SaveAsIsVisible { get; set; } = true;
		public FileSystemItem CurrentFile { get; set; } = currentFile;

		public string ReloadText => "Reload";
		public string SaveText => "Save";
		public string SaveAsText => "Save As";
		public string DeleteLocalFileText => "Delete File";
		public string ReloadIcon => "DatabaseRefresh";
		public string SaveIcon => "ContentSave";
		public string SaveAsIcon => "ContentSavePlus";
		public string DeleteLocalFileIcon => "DeleteForever";

		public void Retarget(FileSystemItem newFile)
		{
			CurrentFile = newFile;
			DocumentRetargeted?.Invoke(this, this);
		}
	}

	static FileSystemItem LocalFile(string path)
		=> new("DISPLAY", path, null, null, null, FileLocation.Local);

	[Test]
	public void AddDocument_WithDuplicatePath_SelectsTheExistingTabInsteadOfThrowing()
	{
		var tabs = new TabViewPageViewModel { OpenInNewTab = true };
		var first = new FakeFileViewModel(LocalFile(@"C:\objdata\A.DAT"));
		var second = new FakeFileViewModel(LocalFile(@"C:\objdata\A.DAT"));

		tabs.AddDocument(first);
		tabs.AddDocument(second);

		using (Assert.EnterMultipleScope())
		{
			Assert.That(tabs.Documents, Has.Count.EqualTo(1));
			Assert.That(tabs.SelectedDocument, Is.SameAs(first));
		}
	}

	[Test]
	public void RetargetingOntoAnAlreadyOpenFile_ClosesTheRetargetedTab()
	{
		var tabs = new TabViewPageViewModel { OpenInNewTab = true };
		var a = new FakeFileViewModel(LocalFile(@"C:\objdata\A.DAT"));
		var b = new FakeFileViewModel(LocalFile(@"C:\objdata\B.DAT"));
		tabs.AddDocument(a);
		tabs.AddDocument(b);

		a.Retarget(LocalFile(@"C:\objdata\B.DAT"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(tabs.Documents, Has.Count.EqualTo(1));
			Assert.That(tabs.Documents[0], Is.SameAs(b));
			Assert.That(tabs.SelectedDocument, Is.SameAs(b));
		}
	}

	[Test]
	public void OpenInNewTabIsVisible_TracksOpenDocuments()
	{
		var tabs = new TabViewPageViewModel();
		var a = new FakeFileViewModel(LocalFile(@"C:\objdata\A.DAT"));
		var b = new FakeFileViewModel(LocalFile(@"C:\objdata\B.DAT"));

		Assert.That(tabs.OpenInNewTabIsVisible, Is.False);

		tabs.AddDocument(a);
		Assert.That(tabs.OpenInNewTabIsVisible, Is.True);

		tabs.AddDocument(b);
		Assert.That(tabs.OpenInNewTabIsVisible, Is.True);

		tabs.RemoveTabCommand.Execute(a).Subscribe(_ => { });
		Assert.That(tabs.OpenInNewTabIsVisible, Is.True);

		tabs.RemoveTabCommand.Execute(b).Subscribe(_ => { });
		Assert.That(tabs.OpenInNewTabIsVisible, Is.False);
	}

	[Test]
	public void RetargetingOntoAnUnopenedFile_KeepsTheTab()
	{
		var tabs = new TabViewPageViewModel { OpenInNewTab = true };
		var a = new FakeFileViewModel(LocalFile(@"C:\objdata\A.DAT"));
		tabs.AddDocument(a);

		a.Retarget(LocalFile(@"C:\objdata\C.DAT"));

		using (Assert.EnterMultipleScope())
		{
			Assert.That(tabs.Documents, Has.Count.EqualTo(1));
			Assert.That(tabs.Documents[0], Is.SameAs(a));
			Assert.That(a.CurrentFile.FileName, Is.EqualTo(@"C:\objdata\C.DAT"));
		}
	}
}
