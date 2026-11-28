using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using CppSpy.App.ViewModels;
using CppSpy.Core;
using CppSpy.Core.Analysis;

namespace CppSpy.App.Views;

public partial class DisasmView : UserControl
{
	private readonly Workspace _ws;

	private List<InstructionRow> _rows = new List<InstructionRow>();

	public Function Function { get; }

	public InstructionRow? Selected => List.SelectedItem as InstructionRow;

	public event Action<ulong>? AddressSelected;

	public event Action<ulong>? TargetActivated;

	public event Action<DisasmAction, InstructionRow?>? ActionRequested;

	public DisasmView(Workspace ws, Function fn)
	{
		InitializeComponent();
		_ws = ws;
		Function = fn;
		Reload();
	}

	public void Reload()
	{
		ulong? num = Selected?.Addr;
		Result<Function> result = Analyzer.Prepare(_ws.Image, Function);
		if (!result.IsOk)
		{
			Header.Text = result.Error;
			List.ItemsSource = null;
			return;
		}
		HashSet<ulong> bookmarks = (from b in _ws.Project.Bookmarks()
			select b.Addr).ToHashSet();
		_rows = Function.Instructions.Select((Instruction i) => new InstructionRow(i, _ws.Image, Function, bookmarks.Contains(i.Addr))).ToList();
		List.ItemsSource = _rows;
		RefreshHeader();
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			SelectAddress(valueOrDefault);
		}
	}

	public void RefreshHeader()
	{
		Function function = Function;
		string value = ((function.Note == null) ? "" : ("   " + function.Note));
		string value2 = ((function.Demangled != null && function.UserName != null) ? ("   [" + function.Demangled + "]") : "");
		Header.Text = $"{function.DisplayName}   0x{function.Addr:X} - 0x{function.End:X}   ({function.Size} bytes, {function.Instructions.Count} instructions){value}{value2}";
	}

	public void RefreshAnnotations()
	{
		HashSet<ulong> hashSet = (from b in _ws.Project.Bookmarks()
			select b.Addr).ToHashSet();
		foreach (InstructionRow row in _rows)
		{
			row.Comment = _ws.Image.Comments.GetValueOrDefault(row.Addr, "");
			row.IsBookmarked = hashSet.Contains(row.Addr);
		}
	}

	public void SelectAddress(ulong addr)
	{
		InstructionRow instructionRow = _rows.FirstOrDefault((InstructionRow r) => r.Addr == addr);
		if (instructionRow != null)
		{
			List.SelectedItem = instructionRow;
			List.ScrollIntoView(instructionRow);
		}
	}

	private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
	{
		if (List.SelectedItem is InstructionRow instructionRow)
		{
			this.AddressSelected?.Invoke(instructionRow.Addr);
		}
	}

	private void OnDoubleClick(object sender, MouseButtonEventArgs e)
	{
		Follow();
	}

	private void Follow()
	{
		InstructionRow selected = Selected;
		if (selected != null)
		{
			ulong? target = selected.Target;
			if (target.HasValue)
			{
				ulong valueOrDefault = target.GetValueOrDefault();
				this.TargetActivated?.Invoke(valueOrDefault);
			}
		}
	}

	private void OnKeyDown(object sender, KeyEventArgs e)
	{
		bool flag = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
		bool flag2 = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
		switch (e.Key)
		{
		default:
			return;
		case Key.Oem1:
			if (!flag2 && !flag)
			{
				Request(DisasmAction.Comment);
				break;
			}
			return;
		case Key.F2:
			Request(DisasmAction.Rename);
			break;
		case Key.B:
			if (flag)
			{
				Request(DisasmAction.Bookmark);
				break;
			}
			return;
		case Key.X:
			if (!flag)
			{
				Request(DisasmAction.XRefs);
				break;
			}
			return;
		case Key.G:
			if (flag && flag2)
			{
				Request(DisasmAction.Cfg);
				break;
			}
			return;
		case Key.P:
			if (flag)
			{
				Request(DisasmAction.Patch);
				break;
			}
			return;
		case Key.Return:
			Follow();
			break;
		}
		e.Handled = true;
	}

	private void Request(DisasmAction action)
	{
		this.ActionRequested?.Invoke(action, Selected);
	}

	private void OnContextMenuOpened(object sender, RoutedEventArgs e)
	{
		FollowItem.IsEnabled = (Selected?.Target).HasValue;
		MenuItem bookmarkItem = BookmarkItem;
		InstructionRow? selected = Selected;
		bookmarkItem.Header = ((selected != null && selected.IsBookmarked) ? "Remove bookmark" : "Add bookmark");
	}

	private void OnComment(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.Comment);
	}

	private void OnRename(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.Rename);
	}

	private void OnBookmark(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.Bookmark);
	}

	private void OnFollow(object s, RoutedEventArgs e)
	{
		Follow();
	}

	private void OnXRefs(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.XRefs);
	}

	private void OnCfg(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.Cfg);
	}

	private void OnPatch(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.Patch);
	}

	private void OnNop(object s, RoutedEventArgs e)
	{
		Request(DisasmAction.Nop);
	}

	private void OnCopyAddress(object s, RoutedEventArgs e)
	{
		InstructionRow selected = Selected;
		if (selected != null)
		{
			TryCopy("0x" + selected.AddrText);
		}
	}

	private void OnCopyInstruction(object s, RoutedEventArgs e)
	{
		InstructionRow selected = Selected;
		if (selected != null)
		{
			TryCopy(selected.AsmText);
		}
	}

	private static void TryCopy(string text)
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
