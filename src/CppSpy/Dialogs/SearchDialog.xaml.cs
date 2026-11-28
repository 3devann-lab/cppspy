using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using CppSpy.Core;
using CppSpy.Core.Analysis;

namespace CppSpy.App.Dialogs;

public partial class SearchDialog : Window
{
	private readonly Workspace _ws;

	private readonly Action<ulong> _navigate;

	private readonly DispatcherTimer _debounce = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(180L)
	};

	private int _generation;

	public SearchDialog(Window owner, Workspace ws, Action<ulong> navigate)
	{
		InitializeComponent();
		base.Owner = owner;
		_ws = ws;
		_navigate = navigate;
		_debounce.Tick += async delegate
		{
			_debounce.Stop();
			await RunAsync();
		};
		_ws.SearchIndexed += OnIndexed;
		base.Closed += delegate
		{
			_ws.SearchIndexed -= OnIndexed;
		};
		base.Loaded += delegate
		{
			Query.Focus();
			UpdateStatus();
		};
	}

	public void FocusQuery(string? text = null)
	{
		if (text != null)
		{
			Query.Text = text;
		}
		Query.Focus();
		Query.SelectAll();
	}

	private void OnIndexed()
	{
		base.Dispatcher.Invoke((Func<Task>)async delegate
		{
			UpdateStatus();
			await RunAsync();
		});
	}

	private void UpdateStatus()
	{
		Status.Text = ((!_ws.SearchReady) ? "Building the search index..." : ((!_ws.Search.InstructionsIndexed) ? "Ready (instructions not indexed)" : "Ready. Type 3+ characters for substring search; double-click a result to jump to it."));
	}

	private void OnQueryChanged(object sender, TextChangedEventArgs e)
	{
		_debounce.Stop();
		_debounce.Start();
	}

	private void OnKindChanged(object sender, RoutedEventArgs e)
	{
		_debounce.Start();
	}

	private async Task RunAsync()
	{
		SearchIndex index = _ws.Search;
		if (index == null)
		{
			Results.ItemsSource = null;
			return;
		}
		string q = Query.Text;
		HashSet<HitKind> kinds = new HashSet<HitKind>();
		if (KSymbols.IsChecked == true)
		{
			kinds.Add(HitKind.Symbol);
		}
		if (KStrings.IsChecked == true)
		{
			kinds.Add(HitKind.String);
		}
		if (KInsns.IsChecked == true)
		{
			kinds.Add(HitKind.Instruction);
		}
		if (KComments.IsChecked == true)
		{
			kinds.Add(HitKind.Comment);
		}
		if (kinds.Count == 0 || q.Trim().Length == 0)
		{
			Results.ItemsSource = null;
			UpdateStatus();
			return;
		}
		int gen = ++_generation;
		List<SearchHit> list = await Task.Run(() => index.Search(q, kinds, 1000));
		if (gen == _generation)
		{
			BinaryImage image = _ws.Image;
			Results.ItemsSource = list.Select((SearchHit h) => new SearchRow(h.Kind.ToString(), h.Addr, (h.Addr == 0L) ? "" : h.Addr.ToString("X8"), image.Describe(h.Addr) ?? "", h.Text)).ToList();
			Status.Text = ((list.Count >= 1000) ? "First 1,000 matches shown. Refine the query." : $"{list.Count:N0} match(es).");
		}
	}

	private void OnResultDoubleClick(object sender, MouseButtonEventArgs e)
	{
		Go();
	}

	private void OnResultsKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Return)
		{
			Go();
			e.Handled = true;
		}
	}

	private void OnQueryKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Down && Results.Items.Count > 0)
		{
			Results.SelectedIndex = Math.Max(Results.SelectedIndex, 0);
			(Results.ItemContainerGenerator.ContainerFromIndex(Results.SelectedIndex) as ListViewItem)?.Focus();
			e.Handled = true;
		}
		else if (e.Key == Key.Return)
		{
			Go();
			e.Handled = true;
		}
		else if (e.Key == Key.Escape)
		{
			Close();
		}
	}

	private void Go()
	{
		SearchRow searchRow = (Results.SelectedItem as SearchRow) ?? ((Results.Items.Count > 0) ? (Results.Items[0] as SearchRow) : null);
		if ((object)searchRow != null && searchRow.Addr != 0L)
		{
			_navigate(searchRow.Addr);
		}
	}
}
