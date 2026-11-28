using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using CppSpy.App.Services;
using CppSpy.Core;

namespace CppSpy.App.Views;

public partial class ConsolePanel : UserControl
{
	private readonly List<string> _history = new List<string>();

	private int _historyPos;

	private Workspace? _ws;

	private bool _busy;

	public ConsolePanel()
	{
		InitializeComponent();
	}

	public void Attach(Workspace? ws)
	{
		_ws = ws;
		Output.Clear();
		Append((ws == null) ? "Open a binary to use the console." : "Ready. Example: Image.Functions.Count");
	}

	public void FocusInput()
	{
		Input.Focus();
	}

	public async Task RunAsync(string code, bool echo = true)
	{
		if (_ws == null)
		{
			Append("No binary is open.");
		}
		else
		{
			if (_busy || string.IsNullOrWhiteSpace(code))
			{
				return;
			}
			_busy = true;
			Input.IsEnabled = false;
			if (echo)
			{
				Append("> " + (code.Contains('\n') ? "(script)" : code));
			}
			try
			{
				(string, string)? tuple = await ProApiClient.RunScriptAsync(_ws, code);
				if (!tuple.HasValue)
				{
					Append("error: script execution failed.");
					return;
				}
				if (tuple.Value.Item1.Length > 0)
				{
					Append(tuple.Value.Item1.TrimEnd());
				}
				if (tuple.Value.Item2 != null)
				{
					Append("error: " + tuple.Value.Item2);
				}
			}
			finally
			{
				_busy = false;
				Input.IsEnabled = true;
				Input.Focus();
			}
		}
	}

	private void Append(string text)
	{
		Output.AppendText(text + Environment.NewLine);
		Output.ScrollToEnd();
	}

	private async void OnInputKeyDown(object sender, KeyEventArgs e)
	{
		switch (e.Key)
		{
		case Key.Return:
		{
			string text = Input.Text;
			if (!string.IsNullOrWhiteSpace(text))
			{
				_history.Add(text);
				_historyPos = _history.Count;
				Input.Clear();
				e.Handled = true;
				await RunAsync(text);
			}
			break;
		}
		case Key.Up:
			if (_historyPos > 0)
			{
				Input.Text = _history[--_historyPos];
				Input.CaretIndex = Input.Text.Length;
				e.Handled = true;
			}
			break;
		case Key.Down:
			if (_historyPos < _history.Count)
			{
				_historyPos++;
				Input.Text = ((_historyPos < _history.Count) ? _history[_historyPos] : "");
				Input.CaretIndex = Input.Text.Length;
				e.Handled = true;
			}
			break;
		}
	}

	private void OnClear(object sender, RoutedEventArgs e)
	{
		Output.Clear();
	}
}
