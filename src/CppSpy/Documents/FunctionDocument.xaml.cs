using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using CppSpy.App.Controls;
using CppSpy.App.Services;
using CppSpy.App.ViewModels;
using CppSpy.App.Views;
using CppSpy.Core;
using CppSpy.Core.Analysis;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Il2Cpp;
using Microsoft.Win32;

namespace CppSpy.App.Documents;

public partial class FunctionDocument : UserControl, IDocumentView
{
	private readonly Workspace _ws;

	private CodeView? _cs;

	private CodeView? _cpp;

	private CodeView? _pseudo;

	private int _csGen;

	private int _cppGen;

	private DisasmView? _asm;

	private CfgView? _graph;

	private bool _loaded;

	public Function Function { get; }

	public string Key => $"fn:{Function.Addr:X}";

	public string Title
	{
		get
		{
			if (!Function.IsPlt)
			{
				return ShortName(Function.DisplayName);
			}
			return Function.DisplayName;
		}
	}

	private MethodInfo? ManagedMethod
	{
		get
		{
			Il2CppProgram il2Cpp = _ws.Il2Cpp;
			if (il2Cpp == null)
			{
				return null;
			}
			if (Function.Il2CppMethod < 0)
			{
				if (Function.Il2CppGeneric < 0)
				{
					return null;
				}
				return il2Cpp.Methods[il2Cpp.GenericMethods[Function.Il2CppGeneric].MethodDefIndex];
			}
			return il2Cpp.Methods[Function.Il2CppMethod];
		}
	}

	private bool Liftable
	{
		get
		{
			if (_ws.Il2Cpp != null && !Function.IsPlt && Function.Size >= 4)
			{
				return Function.Size <= 200000;
			}
			return false;
		}
	}

	public InstructionRow? SelectedRow => _asm?.Selected;

	public bool HasAssembly => _asm != null;

	public event Action<ulong>? AddressSelected;

	public event Action<ulong>? Navigate;

	public event Action<DisasmAction, InstructionRow?>? ActionRequested;

	public event Action<CodeRef>? RefActivated;

	public FunctionDocument(Workspace ws, Function fn)
	{
		InitializeComponent();
		_ws = ws;
		Function = fn;
		bool flag = ManagedMethod != null;
		bool flag2 = !flag && Liftable;
		CsBtn.Visibility = ((!(flag || flag2)) ? Visibility.Collapsed : Visibility.Visible);
		CppBtn.Visibility = ((!(flag || flag2)) ? Visibility.Collapsed : Visibility.Visible);
		PseudoBtn.Visibility = (flag2 ? Visibility.Collapsed : Visibility.Visible);
		_loaded = false;
		CsBtn.IsChecked = flag || flag2;
		AsmBtn.IsChecked = !flag;
		PseudoBtn.IsChecked = !flag && !flag2 && !fn.IsPlt;
		_loaded = true;
		Rebuild();
	}

	public void SelectAddress(ulong addr)
	{
		if (_asm == null)
		{
			AsmBtn.IsChecked = true;
		}
		base.Dispatcher.BeginInvoke((Action)delegate
		{
			_asm?.SelectAddress(addr);
		}, DispatcherPriority.Loaded);
	}

	public void ShowView(string view)
	{
		_loaded = false;
		CsBtn.IsChecked = view == "cs";
		CppBtn.IsChecked = view == "cpp";
		PseudoBtn.IsChecked = view == "pseudo";
		AsmBtn.IsChecked = view == "asm";
		GraphBtn.IsChecked = view == "graph";
		_loaded = true;
		Rebuild();
	}

	public void RefreshContent()
	{
		_asm?.Reload();
		_graph?.Rebuild();
		FillPseudo();
		FillCSharp();
		FillCpp();
		UpdateInfo();
	}

	public void RefreshAnnotations()
	{
		_asm?.RefreshAnnotations();
		FillPseudo();
		FillCSharp();
		FillCpp();
	}

	public void RefreshHeader()
	{
		_asm?.RefreshHeader();
		UpdateInfo();
	}

	private void UpdateInfo()
	{
		Function function = Function;
		MethodInfo managedMethod = ManagedMethod;
		object obj;
		if (managedMethod != null)
		{
			Il2CppProgram il2Cpp = _ws.Il2Cpp;
			if (il2Cpp != null)
			{
				obj = il2Cpp.MethodDisplay(managedMethod) + "   ";
				goto IL_0038;
			}
		}
		obj = "";
		goto IL_0038;
		IL_0038:
		string value = (string)obj;
		Info.Text = $"{value}0x{function.Addr:X}  {function.Size} bytes";
	}

	private void OnViewToggled(object sender, RoutedEventArgs e)
	{
		if (_loaded)
		{
			if (CsBtn.IsChecked != true && CppBtn.IsChecked != true && PseudoBtn.IsChecked != true && AsmBtn.IsChecked != true && GraphBtn.IsChecked != true)
			{
				_loaded = false;
				((ToggleButton)sender).IsChecked = true;
				_loaded = true;
			}
			Rebuild();
		}
	}

	private void OnLayoutToggled(object sender, RoutedEventArgs e)
	{
		if (_loaded)
		{
			Rebuild();
		}
	}

	private void OnExportClick(object sender, RoutedEventArgs e)
	{
		List<(string, string)> list = new List<(string, string)>();
		if (CsBtn.IsChecked == true && _cs != null)
		{
			list.Add(((ManagedMethod != null) ? "C#" : "C# (lifted from machine code)", _cs.Text));
		}
		if (CppBtn.IsChecked == true && _cpp != null)
		{
			list.Add(((ManagedMethod != null) ? "C++ (IL2CPP style)" : "C++ (lifted from machine code)", _cpp.Text));
		}
		if (PseudoBtn.IsChecked == true && _pseudo != null)
		{
			list.Add(("Pseudo C", _pseudo.Text));
		}
		if (list.Count == 0)
		{
			MessageBox.Show(Window.GetWindow(this), "Switch on a text view (C#, C++ or Pseudo C) first.", "Nothing to export", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		bool flag = list.Count == 1 && list[0].Item1.StartsWith("C++", StringComparison.Ordinal);
		string text = (flag ? "cpp" : "cs");
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Export decompiled source",
			Filter = (flag ? "C++ source (*.cpp)|*.cpp|All files (*.*)|*.*" : "C# source (*.cs)|*.cs|All files (*.*)|*.*"),
			FileName = SanitizeFileName(ShortName(Function.DisplayName)) + "." + text
		};
		if (saveFileDialog.ShowDialog(Window.GetWindow(this)) != true)
		{
			return;
		}
		try
		{
			string contents = ((list.Count == 1) ? list[0].Item2 : string.Join("\n\n", list.Select<(string, string), string>(((string Title, string Text) p) => "// ---- " + p.Title + " ----\n" + p.Text)));
			File.WriteAllText(saveFileDialog.FileName, contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			MessageBox.Show(Window.GetWindow(this), ex.Message, "Cannot write file", MessageBoxButton.OK, MessageBoxImage.Exclamation);
		}
	}

	private static string SanitizeFileName(string name)
	{
		char[] invalidFileNameChars = Path.GetInvalidFileNameChars();
		foreach (char oldChar in invalidFileNameChars)
		{
			name = name.Replace(oldChar, '_');
		}
		return name;
	}

	private void Rebuild()
	{
		List<(string, UIElement)> list = new List<(string, UIElement)>();
		if (CsBtn.IsChecked == true && (ManagedMethod != null || Liftable))
		{
			EnsureCSharp();
			list.Add(((ManagedMethod != null) ? "C#" : "C# (lifted from machine code)", _cs));
		}
		if (CppBtn.IsChecked == true && (ManagedMethod != null || Liftable))
		{
			EnsureCpp();
			list.Add(((ManagedMethod != null) ? "C++ (IL2CPP style)" : "C++ (lifted from machine code)", _cpp));
		}
		if (PseudoBtn.IsChecked == true)
		{
			EnsurePseudo();
			list.Add(("Pseudo C (best effort)", _pseudo));
		}
		if (AsmBtn.IsChecked == true)
		{
			EnsureAsm();
			list.Add(("Assembly", _asm));
		}
		if (GraphBtn.IsChecked == true)
		{
			EnsureGraph();
			list.Add(("Control flow graph", _graph));
		}
		foreach (var item in list)
		{
			DetachFromParent(item.Item2);
		}
		Host.Stacked = StackBtn.IsChecked == true;
		Host.SetPanes(list);
		UpdateInfo();
	}

	private static void DetachFromParent(UIElement el)
	{
		if (VisualTreeHelper.GetParent(el) is Panel panel)
		{
			panel.Children.Remove(el);
		}
		else if (VisualTreeHelper.GetParent(el) is Decorator decorator)
		{
			decorator.Child = null;
		}
		else if (VisualTreeHelper.GetParent(el) is ContentControl contentControl)
		{
			contentControl.Content = null;
		}
	}

	private void EnsureCSharp()
	{
		if (_cs == null)
		{
			_cs = new CodeView
			{
				Syntax = "C#"
			};
			_cs.TooltipProvider = (CodeRef r) => RefInfo.Describe(_ws, r);
			_cs.RefActivated += delegate(CodeRef r)
			{
				this.RefActivated?.Invoke(r);
			};
			FillCSharp();
		}
	}

	private async void FillCSharp()
	{
		if (_cs == null)
		{
			return;
		}
		Il2CppProgram p = _ws.Il2Cpp;
		if (p != null)
		{
			MethodDecompiler dec = _ws.Decompiler;
			if (dec != null)
			{
				int gen = ++_csGen;
				MethodInfo managed = ManagedMethod;
				Function fn = Function;
				_cs.ShowMessage("Decompiling...");
				CSharpOptions options = _ws.CSharpOptions;
				try
				{
					SourceDoc document = await Task.Run(delegate
					{
						if (managed != null)
						{
							MethodInfo methodInfo = managed;
							return new CSharpWriter(p, new CSharpOptions
							{
								Annotations = options.Annotations,
								ShowAccessorMethods = true,
								BodyWriter = options.BodyWriter
							}).WriteMethod(methodInfo.Index);
						}
						SourceBuilder sourceBuilder = new SourceBuilder();
						sourceBuilder.Line($"// {fn.DisplayName}   0x{fn.Addr:X}  {fn.Size} bytes");
						dec.WriteNative(fn, sourceBuilder, null);
						return sourceBuilder.Build();
					});
					if (gen == _csGen)
					{
						_cs.SetDocument(document);
					}
					return;
				}
				catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException) ? 1 : 0) != 0)
				{
					if (gen == _csGen)
					{
						_cs.ShowMessage("Cannot decompile this function: " + ex.Message);
					}
					return;
				}
			}
		}
		_cs.ShowMessage("No metadata is attached.");
	}

	private void EnsureCpp()
	{
		if (_cpp == null)
		{
			_cpp = new CodeView
			{
				Syntax = "C++"
			};
			_cpp.TooltipProvider = (CodeRef r) => RefInfo.Describe(_ws, r);
			_cpp.RefActivated += delegate(CodeRef r)
			{
				this.RefActivated?.Invoke(r);
			};
			FillCpp();
		}
	}

	private async void FillCpp()
	{
		if (_cpp == null)
		{
			return;
		}
		Il2CppProgram p = _ws.Il2Cpp;
		if (p != null)
		{
			MethodDecompiler dec = _ws.Decompiler;
			if (dec != null)
			{
				int gen = ++_cppGen;
				MethodInfo managed = ManagedMethod;
				Function fn = Function;
				_cpp.ShowMessage("Decompiling...");
				try
				{
					SourceDoc document = await Task.Run(delegate
					{
						if (managed != null)
						{
							MethodInfo methodInfo = managed;
							return new CppWriter(p, dec).WriteMethod(methodInfo.Index);
						}
						SourceBuilder sourceBuilder = new SourceBuilder();
						sourceBuilder.Line($"// {fn.DisplayName}   0x{fn.Addr:X}  {fn.Size} bytes");
						dec.WriteNativeCpp(fn, sourceBuilder);
						return sourceBuilder.Build();
					});
					if (gen == _cppGen)
					{
						_cpp.SetDocument(document);
					}
					return;
				}
				catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException) ? 1 : 0) != 0)
				{
					if (gen == _cppGen)
					{
						_cpp.ShowMessage("Cannot decompile this function: " + ex.Message);
					}
					return;
				}
			}
		}
		_cpp.ShowMessage("No metadata is attached.");
	}

	private void EnsurePseudo()
	{
		if (_pseudo == null)
		{
			_pseudo = new CodeView
			{
				Syntax = "C++"
			};
			FillPseudo();
		}
	}

	private void FillPseudo()
	{
		if (_pseudo != null)
		{
			if (Function.IsPlt)
			{
				_pseudo.SetText("// Best-effort pseudocode: unstructured, argument counts and types are guesses. Verify against the disassembly.\n// PLT stub: jumps to the imported function through its GOT slot.");
				return;
			}
			if (Function.Size > 400000)
			{
				_pseudo.ShowMessage("Function too large to lift.");
				return;
			}
			Result<Function> result = Analyzer.Prepare(_ws.Image, Function);
			_pseudo.SetText(result.IsOk ? PseudoC.Generate(_ws.Image, Function) : result.Error);
		}
	}

	private void EnsureAsm()
	{
		if (_asm == null)
		{
			_asm = new DisasmView(_ws, Function);
			_asm.AddressSelected += delegate(ulong a)
			{
				this.AddressSelected?.Invoke(a);
			};
			_asm.TargetActivated += delegate(ulong a)
			{
				this.Navigate?.Invoke(a);
			};
			_asm.ActionRequested += delegate(DisasmAction act, InstructionRow? row)
			{
				this.ActionRequested?.Invoke(act, row);
			};
		}
	}

	private void EnsureGraph()
	{
		if (_graph == null)
		{
			_graph = new CfgView(_ws, Function);
			_graph.Navigate += delegate(ulong a)
			{
				this.Navigate?.Invoke(a);
			};
		}
	}

	private static string ShortName(string name)
	{
		int num = 0;
		for (int num2 = name.Length - 1; num2 >= 0; num2--)
		{
			if (name[num2] == '.' && ++num == 2)
			{
				return name.Substring(num2 + 1);
			}
		}
		return name;
	}
}
