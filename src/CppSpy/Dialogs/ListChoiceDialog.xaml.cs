using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;

namespace CppSpy.App.Dialogs;

public partial class ListChoiceDialog : Window
{

	public string? Selected => List.SelectedItem as string;

	public ListChoiceDialog(string title, string prompt, IReadOnlyList<string> items)
	{
		InitializeComponent();
		base.Title = title;
		Prompt.Text = prompt;
		List.ItemsSource = items;
		List.SelectedIndex = 0;
	}

	private void OnOk(object sender, RoutedEventArgs e)
	{
		if (Selected != null)
		{
			base.DialogResult = true;
		}
	}

	private void OnDouble(object sender, MouseButtonEventArgs e)
	{
		OnOk(sender, e);
	}
}
