using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using CppSpy.Core.Analysis;
using CppSpy.Core.Il2Cpp;
using Microsoft.Win32;

namespace CppSpy.App.Views;

public partial class AntiCheatResultsView : UserControl
{
	private readonly string _report;

	public event Action<int>? NavigateToMethod;

	public AntiCheatResultsView(Il2CppProgram p, IReadOnlyList<AntiCheatFinding> findings)
	{
		InitializeComponent();
		List<AntiCheatRow> list = (from f in findings
			select new AntiCheatRow(f.Signal.ToString(), p.TypeName(f.TypeDef), (f.MethodIndex >= 0 && f.MethodIndex < p.Methods.Length) ? p.Methods[f.MethodIndex].Name : "", f.Detail, f.MethodIndex) into r
			orderby r.TypeName, r.MethodName
			select r).ToList();
		Grid.ItemsSource = list;
		int num = findings.Select((AntiCheatFinding f) => f.TypeDef).Distinct().Count();
		CountText.Text = ((list.Count == 0) ? "No matches - nothing tripped a known anti-cheat/anti-tamper pattern in the scanned scripts." : $"{list.Count:N0} finding{((list.Count == 1) ? "" : "s")} across {num:N0} type{((num == 1) ? "" : "s")}");
		_report = AntiCheatReport.ToMarkdown(p, findings);
	}

	private void OnDoubleClick(object sender, MouseButtonEventArgs e)
	{
		if (Grid.SelectedItem is AntiCheatRow { MethodIndex: >=0 } antiCheatRow)
		{
			this.NavigateToMethod?.Invoke(antiCheatRow.MethodIndex);
		}
	}

	private void OnExportReport(object sender, RoutedEventArgs e)
	{
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Export anti-cheat audit report",
			Filter = "Markdown (*.md)|*.md|All files (*.*)|*.*",
			FileName = "anticheat-report.md"
		};
		if (saveFileDialog.ShowDialog(Window.GetWindow(this)) != true)
		{
			return;
		}
		try
		{
			File.WriteAllText(saveFileDialog.FileName, _report, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			MessageBox.Show(Window.GetWindow(this), ex.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}
}
