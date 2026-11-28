using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using CppSpy.App.ViewModels;
using CppSpy.Core;
using CppSpy.Core.Explorer;

namespace CppSpy.App.Controls;

public partial class ExplorerTree : UserControl
{
	private readonly ObservableCollection<ExplorerNodeVm> _roots = new ObservableCollection<ExplorerNodeVm>();

	private readonly List<ExplorerNodeVm> _multi = new List<ExplorerNodeVm>();

	private ExplorerNodeVm? _anchor;

	private bool _quiet;

	public string EmptyMessage { get; set; } = "Nothing to show.";

	private ExplorerNodeVm? Current => Tree.SelectedItem as ExplorerNodeVm;

	public event Action<ExplorerNode, bool>? NodeActivated;

	public event Action<IReadOnlyList<ExplorerNode>>? ExportScriptsRequested;

	public ExplorerTree()
	{
		InitializeComponent();
		Tree.ItemsSource = _roots;
	}

	public void SetRoots(IEnumerable<ExplorerNode> roots)
	{
		_quiet = true;
		try
		{
			_roots.Clear();
			foreach (ExplorerNode root in roots)
			{
				_roots.Add(new ExplorerNodeVm(root));
			}
		}
		finally
		{
			_quiet = false;
		}
		_multi.Clear();
		_anchor = null;
		EmptyText.Text = EmptyMessage;
		EmptyText.Visibility = ((_roots.Count != 0) ? Visibility.Collapsed : Visibility.Visible);
	}

	public void Clear()
	{
		SetRoots(Array.Empty<ExplorerNode>());
	}

	private void OnSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
	{
		if (!_quiet && e.NewValue is ExplorerNodeVm explorerNodeVm)
		{
			ExplorerNode model = explorerNodeVm.Model;
			if (model != null && (!model.HasChildren || model.Tag != null))
			{
				this.NodeActivated?.Invoke(model, arg2: true);
			}
		}
	}

	private void OnDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (!(e.OriginalSource is DependencyObject d))
		{
			return;
		}
		TreeViewItem treeViewItem = FindItem(d);
		if (treeViewItem != null && treeViewItem.DataContext is ExplorerNodeVm explorerNodeVm)
		{
			ExplorerNode model = explorerNodeVm.Model;
			if (model != null && model.Tag != null)
			{
				this.NodeActivated?.Invoke(model, arg2: false);
			}
		}
	}

	private static TreeViewItem? FindItem(DependencyObject d)
	{
		while (d != null && !(d is TreeViewItem))
		{
			d = VisualTreeHelper.GetParent(d);
		}
		return d as TreeViewItem;
	}

	private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e)
	{
		if (!(e.OriginalSource is DependencyObject d))
		{
			return;
		}
		TreeViewItem treeViewItem = FindItem(d);
		if (treeViewItem == null || !(treeViewItem.DataContext is ExplorerNodeVm explorerNodeVm))
		{
			return;
		}
		ModifierKeys modifiers = Keyboard.Modifiers;
		if (modifiers.HasFlag(ModifierKeys.Shift) && _anchor != null)
		{
			List<ExplorerNodeVm> list = Flatten();
			int num = list.IndexOf(_anchor);
			int num2 = list.IndexOf(explorerNodeVm);
			if (num < 0 || num2 < 0)
			{
				return;
			}
			ClearMulti();
			{
				foreach (ExplorerNodeVm item in list.Skip(Math.Min(num, num2)).Take(Math.Abs(num2 - num) + 1))
				{
					item.IsMultiSelected = true;
					_multi.Add(item);
				}
				return;
			}
		}
		if (modifiers.HasFlag(ModifierKeys.Control))
		{
			if (explorerNodeVm.IsMultiSelected)
			{
				explorerNodeVm.IsMultiSelected = false;
				_multi.Remove(explorerNodeVm);
			}
			else
			{
				explorerNodeVm.IsMultiSelected = true;
				_multi.Add(explorerNodeVm);
			}
			_anchor = explorerNodeVm;
		}
		else
		{
			ClearMulti();
			_anchor = explorerNodeVm;
		}
	}

	private void ClearMulti()
	{
		foreach (ExplorerNodeVm item in _multi)
		{
			item.IsMultiSelected = false;
		}
		_multi.Clear();
	}

	private List<ExplorerNodeVm> Flatten()
	{
		List<ExplorerNodeVm> list = new List<ExplorerNodeVm>();
		foreach (ExplorerNodeVm root in _roots)
		{
			Walk(root);
		}
		return list;
		void Walk(ExplorerNodeVm n)
		{
			list.Add(n);
			if (n.IsExpanded)
			{
				foreach (ExplorerNodeVm child in n.Children)
				{
					Walk(child);
				}
			}
		}
	}

	private List<ExplorerNode> SelectedScriptNodes()
	{
		IEnumerable<ExplorerNodeVm> source;
		if (_multi.Count <= 0)
		{
			ExplorerNodeVm current = Current;
			IEnumerable<ExplorerNodeVm> enumerable = ((current == null) ? ((IEnumerable<ExplorerNodeVm>)Array.Empty<ExplorerNodeVm>()) : ((IEnumerable<ExplorerNodeVm>)new ExplorerNodeVm[1] { current }));
			source = enumerable;
		}
		else
		{
			IEnumerable<ExplorerNodeVm> enumerable = _multi;
			source = enumerable;
		}
		return (from v in source
			select v.Model into m
			where m?.Tag is ScriptTag
			select (m)).ToList();
	}

	private void OnKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key != Key.Return)
		{
			return;
		}
		ExplorerNodeVm current = Current;
		if (current == null)
		{
			return;
		}
		ExplorerNode model = current.Model;
		if (model == null)
		{
			return;
		}
		if (model.Tag != null)
		{
			this.NodeActivated?.Invoke(model, arg2: false);
		}
		else
		{
			ExplorerNodeVm current2 = Current;
			if (current2 != null)
			{
				current2.IsExpanded = !current2.IsExpanded;
			}
		}
		e.Handled = true;
	}

	private void OnContextMenuOpened(object sender, RoutedEventArgs e)
	{
		List<ExplorerNode> list = SelectedScriptNodes();
		Visibility visibility = ((list.Count <= 0) ? Visibility.Collapsed : Visibility.Visible);
		ExportSelectedItem.Visibility = visibility;
		ExportSeparator.Visibility = visibility;
		if (list.Count > 0)
		{
			ExportSelectedItem.Header = $"Export Selected Script{((list.Count == 1) ? "" : "s")} ({list.Count})...";
		}
	}

	private void OnMenuExportSelected(object sender, RoutedEventArgs e)
	{
		List<ExplorerNode> list = SelectedScriptNodes();
		if (list.Count > 0)
		{
			this.ExportScriptsRequested?.Invoke(list);
		}
	}

	private void OnMenuOpen(object sender, RoutedEventArgs e)
	{
		ExplorerNodeVm current = Current;
		if (current != null)
		{
			ExplorerNode model = current.Model;
			if (model != null && model.Tag != null)
			{
				this.NodeActivated?.Invoke(model, arg2: false);
			}
		}
	}

	private void OnMenuCopyName(object sender, RoutedEventArgs e)
	{
		ExplorerNodeVm current = Current;
		if (current != null)
		{
			CopyText(current.Title);
		}
	}

	private void OnMenuCopyAddress(object sender, RoutedEventArgs e)
	{
		ExplorerNodeVm current = Current;
		if (current == null)
		{
			return;
		}
		ExplorerNode model = current.Model;
		if (model != null)
		{
			string text = ((!(model.Tag is Function function)) ? model.Detail : ("0x" + function.Addr.ToString("X")));
			string text2 = text;
			if (text2 != null)
			{
				CopyText(text2);
			}
		}
	}

	private void OnMenuExpand(object sender, RoutedEventArgs e)
	{
		ExplorerNodeVm current = Current;
		if (current == null)
		{
			return;
		}
		foreach (ExplorerNodeVm item in current.Children.Take(500))
		{
			item.IsExpanded = true;
		}
		current.IsExpanded = true;
	}

	private void OnMenuCollapseAll(object sender, RoutedEventArgs e)
	{
		foreach (ExplorerNodeVm root in _roots)
		{
			Collapse(root);
		}
	}

	private static void Collapse(ExplorerNodeVm n)
	{
		if (!n.IsExpanded)
		{
			return;
		}
		foreach (ExplorerNodeVm child in n.Children)
		{
			Collapse(child);
		}
		n.IsExpanded = false;
	}

	private static void CopyText(string text)
	{
		try
		{
			Clipboard.SetText(text);
		}
		catch (ExternalException)
		{
		}
	}
}
