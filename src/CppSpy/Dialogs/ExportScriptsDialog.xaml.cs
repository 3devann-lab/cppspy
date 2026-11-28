using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using CppSpy.Core;
using Microsoft.Win32;

namespace CppSpy.App.Dialogs;

public partial class ExportScriptsDialog : Window
{

	public string Folder => PathDisplay.Expand(FolderBox.Text.Trim());

	public bool IncludeBodies => BodiesBox.IsChecked == true;

	private ExportScriptsDialog(int count, string? initialFolder)
	{
		InitializeComponent();
		Prompt.Text = $"Exporting {count:N0} script{((count == 1) ? "" : "s")} as C# and C++.";
		FolderBox.Text = PathDisplay.Mask(initialFolder ?? "");
		base.Loaded += delegate
		{
			FolderBox.Focus();
			FolderBox.SelectAll();
		};
	}

	public static (string Folder, bool IncludeBodies)? Ask(Window owner, int count, string? initialFolder = null)
	{
		ExportScriptsDialog exportScriptsDialog = new ExportScriptsDialog(count, initialFolder)
		{
			Owner = owner
		};
		if (exportScriptsDialog.ShowDialog() != true)
		{
			return null;
		}
		return (exportScriptsDialog.Folder, exportScriptsDialog.IncludeBodies);
	}

	private void OnBrowse(object sender, RoutedEventArgs e)
	{
		OpenFolderDialog openFolderDialog = new OpenFolderDialog
		{
			Title = "Choose a destination folder"
		};
		if (FolderBox.Text.Length > 0)
		{
			openFolderDialog.InitialDirectory = PathDisplay.Expand(FolderBox.Text);
		}
		if (openFolderDialog.ShowDialog(this) == true)
		{
			FolderBox.Text = PathDisplay.Mask(openFolderDialog.FolderName);
		}
	}

	private void OnOk(object sender, RoutedEventArgs e)
	{
		if (Folder.Length == 0)
		{
			Hint.Text = "Choose a destination folder first.";
			Hint.Foreground = Brushes.IndianRed;
			Hint.Visibility = Visibility.Visible;
		}
		else
		{
			base.DialogResult = true;
		}
	}
}
