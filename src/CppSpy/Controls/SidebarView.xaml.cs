using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;
using CppSpy.App.Services;
using CppSpy.Core;
using CppSpy.Core.Analysis;
using CppSpy.Core.Explorer;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.App.Controls;

public partial class SidebarView : UserControl
{
	private readonly DispatcherTimer _debounce = new DispatcherTimer
	{
		Interval = TimeSpan.FromMilliseconds(220L)
	};

	private Workspace? _ws;

	private int _generation;

	private bool _built;

	private bool _initialized;

	private readonly HashSet<SidebarTab> _populated = new HashSet<SidebarTab>();

	private List<SecretFinding>? _secretsCache;

	public SidebarTab Current { get; private set; } = SidebarTab.Functions;

	public event Action<ExplorerNode, bool>? NodeActivated;

	public event Action<IReadOnlyList<ExplorerNode>>? ExportScriptsRequested;

	public SidebarView()
	{
		InitializeComponent();
		_debounce.Tick += async delegate
		{
			_debounce.Stop();
			await ApplyFilterAsync();
		};
		ExplorerTree[] array = new ExplorerTree[6] { TypesTree, ScriptsTree, FunctionsTree, StringsTree, BinaryTree, SecretsTree };
		foreach (ExplorerTree obj in array)
		{
			obj.NodeActivated += delegate(ExplorerNode n, bool preview)
			{
				this.NodeActivated?.Invoke(n, preview);
			};
			obj.ExportScriptsRequested += delegate(IReadOnlyList<ExplorerNode> nodes)
			{
				this.ExportScriptsRequested?.Invoke(nodes);
			};
		}
		TypesTree.EmptyMessage = "No managed types.\nLoad a global-metadata.dat\n(File > Load IL2CPP metadata).";
		ScriptsTree.EmptyMessage = "No scripts.\nLoad a global-metadata.dat\nto list the game's scripts.";
		FunctionsTree.EmptyMessage = "No functions found.";
		StringsTree.EmptyMessage = "No strings found.";
		SecretsTree.EmptyMessage = "Nothing found.\nChecked every string and managed\nliteral for known secret shapes.";
		_initialized = true;
		ShowTab(SidebarTab.Functions);
		DeobfuscateButton.IsEnabled = ProGate.IsPro;
		DeobfuscateButton.Visibility = ((!ProGate.IsPro) ? Visibility.Collapsed : Visibility.Visible);
	}

	private ExplorerTree TreeFor(SidebarTab t)
	{
		return t switch
		{
			SidebarTab.Types => TypesTree, 
			SidebarTab.Scripts => ScriptsTree, 
			SidebarTab.Strings => StringsTree, 
			SidebarTab.Binary => BinaryTree, 
			SidebarTab.Secrets => SecretsTree, 
			_ => FunctionsTree, 
		};
	}

	public void Attach(Workspace? ws)
	{
		_ws = ws;
		DeobfuscateButton.IsEnabled = ProGate.IsPro && ws != null;
		DeobfuscateButton.Visibility = ((!ProGate.IsPro) ? Visibility.Collapsed : Visibility.Visible);
		_populated.Clear();
		_secretsCache = null;
		_built = false;
		Filter.Clear();
		ExplorerTree[] array = new ExplorerTree[6] { TypesTree, ScriptsTree, FunctionsTree, StringsTree, BinaryTree, SecretsTree };
		for (int i = 0; i < array.Length; i++)
		{
			array[i].Clear();
		}
		DeobfuscateButton.IsEnabled = ProGate.IsPro && ws?.Il2Cpp != null;
		bool flag = ws?.Il2Cpp != null;
		TabTypes.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		TabScripts.Visibility = ((!flag) ? Visibility.Collapsed : Visibility.Visible);
		TabBar.Columns = (flag ? 6 : 4);
		if (ws == null)
		{
			Summary.Text = "";
			return;
		}
		_built = true;
		SelectTab((!flag) ? SidebarTab.Functions : SidebarTab.Types);
		Summary.Text = SummaryText();
	}

	private string SummaryText()
	{
		if (_ws == null)
		{
			return "";
		}
		BinaryImage image = _ws.Image;
		Il2CppProgram il2Cpp = _ws.Il2Cpp;
		if (il2Cpp == null)
		{
			return n(image.Functions.Count) + " functions · " + n(image.Strings.Count) + " strings";
		}
		return $"{n(il2Cpp.Types.Length)} types · {n(image.Functions.Count)} functions · {n(image.Strings.Count + il2Cpp.Meta.StringLiterals.Length)} strings";
		static string n(int v)
		{
			return v.ToString("N0", CultureInfo.InvariantCulture);
		}
	}

	public void SelectTab(SidebarTab tab)
	{
		RadioButton radioButton = tab switch
		{
			SidebarTab.Types => TabTypes, 
			SidebarTab.Scripts => TabScripts, 
			SidebarTab.Strings => TabStrings, 
			SidebarTab.Binary => TabBinary, 
			SidebarTab.Secrets => TabSecrets, 
			_ => TabFunctions, 
		};
		if (radioButton.IsChecked == true)
		{
			ShowTab(tab);
		}
		else
		{
			radioButton.IsChecked = true;
		}
	}

	private void OnTabChecked(object sender, RoutedEventArgs e)
	{
		if (_initialized && sender is RadioButton { Tag: string tag } && Enum.TryParse<SidebarTab>(tag, out var result))
		{
			ShowTab(result);
		}
	}

	private void ShowTab(SidebarTab tab)
	{
		Current = tab;
		SidebarTab[] values = Enum.GetValues<SidebarTab>();
		foreach (SidebarTab sidebarTab in values)
		{
			TreeFor(sidebarTab).Visibility = ((sidebarTab != tab) ? Visibility.Collapsed : Visibility.Visible);
		}
		TextBlock hint = Hint;
		hint.Text = tab switch
		{
			SidebarTab.Types => "Filter types, methods, fields", 
			SidebarTab.Scripts => "Filter scripts (e.g. GorillaPlayer)", 
			SidebarTab.Functions => "Filter functions or addresses", 
			SidebarTab.Strings => "Filter strings", 
			SidebarTab.Secrets => "Filter findings", 
			_ => "Filter (Ctrl+L)", 
		};
		if (tab == SidebarTab.Secrets)
		{
			SecretsTree.EmptyMessage = (ProGate.IsPro ? "Nothing found.\nChecked every string and managed\nliteral for known secret shapes." : "The Secrets Scanner is a CPPSpy Pro feature.\nPro > Activate License... to unlock it.");
		}
		if (_built)
		{
			Populate(tab);
		}
	}

	private async Task Populate(SidebarTab tab)
	{
		if (_ws == null)
		{
			return;
		}
		if (!string.IsNullOrWhiteSpace(Filter.Text))
		{
			await ApplyFilterAsync();
		}
		else if (_populated.Add(tab))
		{
			if (tab == SidebarTab.Secrets && ProGate.IsPro)
			{
				await EnsureSecretsAsync();
			}
			TreeFor(tab).SetRoots(Roots(tab));
		}
	}

	private async void OnDeobfuscate(object sender, RoutedEventArgs e)
	{
		if (_ws == null)
		{
			return;
		}
		Window window = Window.GetWindow(this);
		if (!ProGate.IsPro)
		{
			if (window is MainWindow mainWindow)
			{
				mainWindow.PromptActivatePro();
			}
		}
		else if (window is MainWindow mainWindow2)
		{
			await mainWindow2.DeobfuscateMetadataAsync();
		}
	}

	private async Task EnsureSecretsAsync()
	{
		if (_secretsCache == null && _ws != null)
		{
			List<SecretFinding> list = await ProApiClient.SecretsScanAsync(_ws);
			if (list == null)
			{
				SecretsTree.EmptyMessage = ProApiClient.LastError ?? "Secrets scan failed.";
				_secretsCache = new List<SecretFinding>();
			}
			else
			{
				SecretsTree.EmptyMessage = "Nothing found.\nChecked every string and managed\nliteral for known secret shapes.";
				_secretsCache = list;
			}
		}
	}

	private IReadOnlyList<ExplorerNode> Roots(SidebarTab tab)
	{
		Workspace ws = _ws;
		switch (tab)
		{
		case SidebarTab.Types:
		{
			Il2CppProgram il2Cpp2 = ws.Il2Cpp;
			if (il2Cpp2 != null)
			{
				return ExplorerBuilder.Types(il2Cpp2);
			}
			break;
		}
		case SidebarTab.Scripts:
		{
			Il2CppProgram il2Cpp = ws.Il2Cpp;
			if (il2Cpp != null)
			{
				return ExplorerBuilder.Scripts(il2Cpp);
			}
			break;
		}
		case SidebarTab.Functions:
			return ExplorerBuilder.Functions(ws.Image);
		case SidebarTab.Strings:
			return ExplorerBuilder.Strings(ws.Image);
		case SidebarTab.Binary:
			return ExplorerBuilder.Binary(ws.Image, ws.Project.Bookmarks());
		case SidebarTab.Secrets:
			if (ProGate.IsPro && _secretsCache != null)
			{
				return ExplorerBuilder.Secrets(ws.Image, _secretsCache);
			}
			break;
		}
		return Array.Empty<ExplorerNode>();
	}

	public void RefreshBinary()
	{
		_populated.Remove(SidebarTab.Binary);
		if (_ws != null && Current == SidebarTab.Binary && string.IsNullOrWhiteSpace(Filter.Text))
		{
			Populate(SidebarTab.Binary);
		}
	}

	public void RefreshActive()
	{
		if (_ws != null)
		{
			_populated.Remove(Current);
			Populate(Current);
		}
	}

	public void SetFilter(string text)
	{
		Filter.Text = text;
	}

	public void FocusFilter()
	{
		Filter.Focus();
		Filter.SelectAll();
	}

	private void OnFilterChanged(object sender, TextChangedEventArgs e)
	{
		Hint.Visibility = ((Filter.Text.Length != 0) ? Visibility.Collapsed : Visibility.Visible);
		_debounce.Stop();
		_debounce.Start();
	}

	private void OnFilterKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.Escape)
		{
			Filter.Clear();
			e.Handled = true;
		}
		else if (e.Key == Key.Down)
		{
			TreeFor(Current).Focus();
			e.Handled = true;
		}
	}

	private async Task ApplyFilterAsync()
	{
		if (_ws == null || !_built)
		{
			return;
		}
		SidebarTab tab = Current;
		string q = Filter.Text.Trim();
		ExplorerTree tree = TreeFor(tab);
		int gen = ++_generation;
		if (q.Length == 0)
		{
			_populated.Remove(tab);
			await Populate(tab);
			Summary.Text = SummaryText();
			return;
		}
		Workspace ws = _ws;
		if (tab == SidebarTab.Secrets && ProGate.IsPro)
		{
			await EnsureSecretsAsync();
		}
		List<SecretFinding> secretsCache = _secretsCache;
		IReadOnlyList<ExplorerNode> readOnlyList = await Task.Run(delegate
		{
			switch (tab)
			{
			case SidebarTab.Types:
			{
				Il2CppProgram il2Cpp2 = ws.Il2Cpp;
				if (il2Cpp2 != null)
				{
					return ExplorerBuilder.SearchTypes(il2Cpp2, q);
				}
				break;
			}
			case SidebarTab.Scripts:
			{
				Il2CppProgram il2Cpp = ws.Il2Cpp;
				if (il2Cpp != null)
				{
					return ExplorerBuilder.SearchScripts(il2Cpp, q);
				}
				break;
			}
			case SidebarTab.Strings:
				return ExplorerBuilder.SearchStrings(ws.Image, q);
			case SidebarTab.Binary:
				return ExplorerBuilder.SearchFunctions(ws.Image, q, 500);
			case SidebarTab.Secrets:
				if (ProGate.IsPro && secretsCache != null)
				{
					return ExplorerBuilder.SearchSecrets(ws.Image, secretsCache, q);
				}
				return Array.Empty<ExplorerNode>();
			}
			return ExplorerBuilder.SearchFunctions(ws.Image, q);
		});
		if (gen == _generation)
		{
			_populated.Remove(tab);
			tree.EmptyMessage = "No matches for “" + q + "”.";
			tree.SetRoots(readOnlyList);
			Summary.Text = ((readOnlyList.Count == 0) ? "No matches" : ($"{readOnlyList.Count:N0} match(es)" + ((readOnlyList.Count >= 500) ? " (showing the first ones)" : "")));
		}
	}
}
