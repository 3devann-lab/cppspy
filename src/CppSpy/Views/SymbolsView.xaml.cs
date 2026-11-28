using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using CppSpy.Core;

namespace CppSpy.App.Views;

public partial class SymbolsView : UserControl
{
	private readonly List<SymbolRow> _imports;

	private readonly List<SymbolRow> _exports;

	public event Action<ulong>? Navigate;

	public SymbolsView(BinaryImage image)
	{
		InitializeComponent();
		_imports = image.Imports.Select((Symbol s) => new SymbolRow(s.Name, s.Demangled ?? "", s.Library ?? "(unknown)", Hex(s.PltAddr), Hex(s.GotAddr), "", "", s.Kind.ToString(), (s.PltAddr != 0L) ? s.PltAddr : s.GotAddr)).ToList();
		_exports = image.Exports.Select((Symbol s) => new SymbolRow(s.Name, s.Demangled ?? "", "", "", "", Hex(s.Addr), s.Size.ToString(), s.Kind.ToString(), s.Addr)).ToList();
		ImportsTab.Header = $"Imports ({_imports.Count:N0})";
		ExportsTab.Header = $"Exports ({_exports.Count:N0})";
		Apply();
		static string Hex(ulong v)
		{
			if (v != 0L)
			{
				return v.ToString("X8");
			}
			return "";
		}
	}

	private void Apply()
	{
		string f = Filter.Text.Trim();
		ImportsGrid.ItemsSource = _imports.Where(Match).ToList();
		ExportsGrid.ItemsSource = _exports.Where(Match).ToList();
		bool Match(SymbolRow r)
		{
			if (f.Length != 0 && !r.Name.Contains(f, StringComparison.OrdinalIgnoreCase) && !r.Demangled.Contains(f, StringComparison.OrdinalIgnoreCase))
			{
				return r.Library.Contains(f, StringComparison.OrdinalIgnoreCase);
			}
			return true;
		}
	}

	private void OnFilterChanged(object sender, TextChangedEventArgs e)
	{
		Apply();
	}

	private void OnImportDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (ImportsGrid.SelectedItem is SymbolRow { Target: not 0uL } symbolRow)
		{
			this.Navigate?.Invoke(symbolRow.Target);
		}
	}

	private void OnExportDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (ExportsGrid.SelectedItem is SymbolRow { Target: not 0uL } symbolRow)
		{
			this.Navigate?.Invoke(symbolRow.Target);
		}
	}
}
