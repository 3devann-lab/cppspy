using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace CppSpy.App.Dialogs;

public partial class InputDialog : Window
{
	private readonly Func<string, string?>? _validate;

	public string Value => Box.Text;

	private InputDialog(string title, string prompt, string initial, string? hint, Func<string, string?>? validate)
	{
		InitializeComponent();
		base.Title = title;
		Prompt.Text = prompt;
		Box.Text = initial;
		Hint.Text = hint ?? "";
		Hint.Visibility = ((hint == null) ? Visibility.Collapsed : Visibility.Visible);
		_validate = validate;
		base.Loaded += delegate
		{
			Box.Focus();
			Box.SelectAll();
		};
	}

	public static string? Ask(Window owner, string title, string prompt, string initial = "", string? hint = null, Func<string, string?>? validate = null)
	{
		InputDialog inputDialog = new InputDialog(title, prompt, initial, hint, validate)
		{
			Owner = owner
		};
		if (inputDialog.ShowDialog() != true)
		{
			return null;
		}
		return inputDialog.Value;
	}

	private void OnOk(object sender, RoutedEventArgs e)
	{
		string text = _validate?.Invoke(Box.Text);
		if (text != null)
		{
			Hint.Text = text;
			Hint.Visibility = Visibility.Visible;
			Hint.Foreground = Brushes.IndianRed;
		}
		else
		{
			base.DialogResult = true;
		}
	}
}
