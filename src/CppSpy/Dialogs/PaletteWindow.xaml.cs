using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;

namespace CppSpy.App.Dialogs;

public partial class PaletteWindow : Window
{
	private readonly Func<string, IReadOnlyList<PaletteItem>> _query;

	private readonly Action<PaletteItem> _invoke;

	private readonly bool _showAllWhenEmpty;

	private readonly DispatcherTimer _debounce = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(110L)
	};

	private bool _closing;

	public PaletteWindow(Window owner, string placeholder, Func<string, IReadOnlyList<PaletteItem>> query, Action<PaletteItem> invoke, bool showAllWhenEmpty = false)
	{
		InitializeComponent();
		base.Owner = owner;
		_query = query;
		_invoke = invoke;
		_showAllWhenEmpty = showAllWhenEmpty;
		Query.ToolTip = placeholder;
		base.Left = owner.Left + (owner.ActualWidth - base.Width) / 2.0;
		base.Top = owner.Top + 90.0;
		_debounce.Tick += delegate
		{
			_debounce.Stop();
			Refresh();
		};
		base.Loaded += delegate
		{
			Query.Focus();
			if (_showAllWhenEmpty)
			{
				Refresh();
			}
		};
	}

	private void OnQueryChanged(object sender, TextChangedEventArgs e)
	{
		_debounce.Stop();
		_debounce.Start();
	}

	private void Refresh()
	{
		string text = Query.Text.Trim();
		IReadOnlyList<PaletteItem> readOnlyList;
		if (text.Length != 0 || _showAllWhenEmpty)
		{
			readOnlyList = _query(text);
		}
		else
		{
			IReadOnlyList<PaletteItem> readOnlyList2 = Array.Empty<PaletteItem>();
			readOnlyList = readOnlyList2;
		}
		IReadOnlyList<PaletteItem> readOnlyList3 = readOnlyList;
		Results.ItemsSource = readOnlyList3;
		Results.Visibility = ((readOnlyList3.Count == 0) ? Visibility.Collapsed : Visibility.Visible);
		if (readOnlyList3.Count > 0)
		{
			Results.SelectedIndex = 0;
		}
	}

	private void OnKeyDown(object sender, KeyEventArgs e)
	{
		switch (e.Key)
		{
		case Key.Escape:
			CloseOnce();
			e.Handled = true;
			break;
		case Key.Down:
			Move(1);
			e.Handled = true;
			break;
		case Key.Up:
			Move(-1);
			e.Handled = true;
			break;
		case Key.Return:
			Accept();
			e.Handled = true;
			break;
		}
	}

	private void Move(int delta)
	{
		if (Results.Items.Count != 0)
		{
			Results.SelectedIndex = Math.Clamp(Results.SelectedIndex + delta, 0, Results.Items.Count - 1);
			Results.ScrollIntoView(Results.SelectedItem);
		}
	}

	private void Accept()
	{
		if (Results.SelectedItem is PaletteItem obj)
		{
			CloseOnce();
			_invoke(obj);
		}
	}

	private void OnDouble(object sender, MouseButtonEventArgs e)
	{
		Accept();
	}

	private void OnDeactivated(object? sender, EventArgs e)
	{
		CloseOnce();
	}

	private void CloseOnce()
	{
		if (!_closing)
		{
			_closing = true;
			Close();
		}
	}
}
