using Gui.Models;
using Gui.ViewModels;
using NUnit.Framework;

namespace Tests;

/// <summary>
/// Regression tests for the crash when opening any object: ReactiveUI.Fody could not rewrite the
/// constructor assignment to the compiler-generated backing field of a <c>[Reactive]</c> property
/// declared on a generic type, leaving a reference to a field the weaver had deleted. Constructing
/// any file view model then threw <see cref="System.MissingFieldException"/>.
/// </summary>
[TestFixture]
public class BaseFileViewModelTests
{
	sealed class TestFileViewModel(FileSystemItem currentFile)
		: BaseFileViewModel<DummyModel>(currentFile, null!)
	{
		public override void Load() { }

		public override void Save() { }

		public override Task<string?> SaveAsAsync(SaveParameters saveParameters)
			=> Task.FromResult<string?>(null);
	}

	static FileSystemItem LocalFile()
		=> new("DISPLAY", @"C:\objdata\A.DAT", null, null, null, FileLocation.Local);

	[Test]
	public void SaveButtonsAreVisibleByDefault()
	{
		using var viewModel = new TestFileViewModel(LocalFile());

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.SaveIsVisible, Is.True);
			Assert.That(viewModel.SaveAsIsVisible, Is.True);
		}
	}

	[Test]
	public void SaveButtonsCanBeHidden()
	{
		using var viewModel = new TestFileViewModel(LocalFile())
		{
			SaveIsVisible = false,
			SaveAsIsVisible = false,
		};

		using (Assert.EnterMultipleScope())
		{
			Assert.That(viewModel.SaveIsVisible, Is.False);
			Assert.That(viewModel.SaveAsIsVisible, Is.False);
		}
	}
}
