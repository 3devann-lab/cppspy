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
using CppSpy.App.Controls;
using CppSpy.App.Services;
using CppSpy.Core;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Il2Cpp;
using Microsoft.Win32;

namespace CppSpy.App.Documents;

public partial class ScriptDocument : UserControl, IDocumentView
{
	private sealed record OutlineItem(string Label, int MethodIndex)
	{
		public override string ToString()
		{
			return Label;
		}
	}

	private readonly Workspace _ws;

	private readonly CodeView _cs = new CodeView
	{
		Syntax = "C#"
	};

	private readonly CodeView _cpp = new CodeView
	{
		Syntax = "C++"
	};

	private int _generation;

	private bool _loaded;

	private bool _loading;

	private int? _pendingMethod;

	public int TypeDef { get; }

	public string Key => $"script:{TypeDef}";

	public string Title => ScriptName + ".cs";

	private string ScriptName => TypeTable.StripArity(_ws.Il2Cpp.Types[TypeDef].RawName);

	public double CodeFontSize
	{
		get
		{
			return _cs.CodeFontSize;
		}
		set
		{
			_cs.CodeFontSize = value;
			_cpp.CodeFontSize = value;
		}
	}

	public event Action<CodeRef>? RefActivated;

	public ScriptDocument(Workspace ws, int typeDef)
	{
		InitializeComponent();
		_ws = ws;
		TypeDef = typeDef;
		CodeView[] array = new CodeView[2] { _cs, _cpp };
		foreach (CodeView obj in array)
		{
			obj.TooltipProvider = (CodeRef r) => RefInfo.Describe(_ws, r);
			obj.RefActivated += delegate(CodeRef r)
			{
				this.RefActivated?.Invoke(r);
			};
			obj.CodeFontSize = 13.0;
		}
		_loaded = true;
		Rebuild();
		LoadAsync();
	}

	public void RefreshContent()
	{
		LoadAsync();
	}

	public void ScrollToMethod(int methodIndex)
	{
		SourceDoc? document = _cs.Document;
		if (document != null && document.MethodAnchors.TryGetValue(methodIndex, out var value))
		{
			_cs.ScrollToOffset(value);
		}
		SourceDoc? document2 = _cpp.Document;
		if (document2 != null && document2.MethodAnchors.TryGetValue(methodIndex, out var value2))
		{
			_cpp.ScrollToOffset(value2);
		}
		if (_cs.Document == null)
		{
			_pendingMethod = methodIndex;
		}
	}

	private void OnViewToggled(object sender, RoutedEventArgs e)
	{
		if (_loaded)
		{
			if (CsBtn.IsChecked != true && CppBtn.IsChecked != true)
			{
				_loaded = false;
				((ToggleButton)sender).IsChecked = true;
				_loaded = true;
			}
			Rebuild();
		}
	}

	private void Rebuild()
	{
		List<(string, UIElement)> list = new List<(string, UIElement)>();
		if (CsBtn.IsChecked == true)
		{
			list.Add(("C# (recovered)", _cs));
		}
		if (CppBtn.IsChecked == true)
		{
			list.Add(("C++ (IL2CPP style)", _cpp));
		}
		foreach (var item in list)
		{
			Detach(item.Item2);
		}
		Host.Stacked = StackBtn.IsChecked == true;
		Host.SetPanes(list);
	}

	private static void Detach(UIElement el)
	{
		DependencyObject parent = VisualTreeHelper.GetParent(el);
		if (parent is Panel panel)
		{
			panel.Children.Remove(el);
		}
		else if (parent is Decorator decorator)
		{
			decorator.Child = null;
		}
		else if (parent is ContentControl contentControl)
		{
			contentControl.Content = null;
		}
	}

	private async Task LoadAsync()
	{
		Il2CppProgram p = _ws.Il2Cpp;
		if (p == null)
		{
			return;
		}
		MethodDecompiler dec = _ws.Decompiler;
		if (dec == null)
		{
			return;
		}
		int gen = ++_generation;
		_cs.ShowMessage("Decompiling " + Title + "...");
		_cpp.ShowMessage("Decompiling " + Title + "...");
		Info.Text = "decompiling...";
		CSharpOptions options = _ws.CSharpOptions;
		DateTime started = DateTime.UtcNow;
		try
		{
			var (sourceDoc, document) = await Task.Run(delegate
			{
				CSharpWriter cSharpWriter = new CSharpWriter(p, new CSharpOptions
				{
					Annotations = options.Annotations,
					ShowAccessorMethods = true,
					BodyWriter = options.BodyWriter
				});
				dec.BeginDocument(TimeSpan.FromSeconds(60L), 98304);
				try
				{
					SourceDoc item = cSharpWriter.WriteType(TypeDef);
					SourceDoc item2 = new CppWriter(p, dec).WriteType(TypeDef);
					return (cs: item, cpp: item2);
				}
				finally
				{
					dec.EndDocument();
				}
			});
			if (gen == _generation)
			{
				_cs.SetDocument(sourceDoc);
				_cpp.SetDocument(document);
				FillOutline(p, sourceDoc);
				TypeInfo typeInfo = p.Types[TypeDef];
				string value = ((typeInfo.ImageIndex >= 0) ? p.Images[typeInfo.ImageIndex].ShortName : "");
				Info.Text = $"{p.TypeName(TypeDef)} · {value} · {(DateTime.UtcNow - started).TotalSeconds:0.0}s";
				int? pendingMethod = _pendingMethod;
				if (pendingMethod.HasValue)
				{
					int valueOrDefault = pendingMethod.GetValueOrDefault();
					_pendingMethod = null;
					ScrollToMethod(valueOrDefault);
				}
			}
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException) ? 1 : 0) != 0)
		{
			if (gen == _generation)
			{
				_cs.ShowMessage("Cannot decompile this script: " + ex.Message);
				_cpp.ShowMessage("Cannot decompile this script: " + ex.Message);
				Info.Text = "failed";
			}
		}
	}

	private void FillOutline(Il2CppProgram p, SourceDoc doc)
	{
		_loading = true;
		Outline.Items.Clear();
		Outline.Items.Add(new OutlineItem("Jump to...", -1));
		foreach (KeyValuePair<int, int> item in doc.MethodAnchors.OrderBy((KeyValuePair<int, int> kv) => kv.Value))
		{
			item.Deconstruct(out var key, out var _);
			int num = key;
			MethodInfo m = p.Methods[num];
			Outline.Items.Add(new OutlineItem(p.Index.MethodSignature(m, withReturn: false), num));
		}
		Outline.SelectedIndex = 0;
		_loading = false;
	}

	private void OnOutlineChanged(object sender, SelectionChangedEventArgs e)
	{
		if (!_loading && Outline.SelectedItem is OutlineItem { MethodIndex: >=0 } outlineItem)
		{
			ScrollToMethod(outlineItem.MethodIndex);
		}
	}

	private void OnExportClick(object sender, RoutedEventArgs e)
	{
		List<(string, string)> list = new List<(string, string)>();
		if (CsBtn.IsChecked == true)
		{
			list.Add(("C# (recovered)", _cs.Text));
		}
		if (CppBtn.IsChecked == true)
		{
			list.Add(("C++ (IL2CPP)", _cpp.Text));
		}
		if (list.Count == 0)
		{
			MessageBox.Show(Window.GetWindow(this), "Switch on C# or C++ first.", "Nothing to export", MessageBoxButton.OK, MessageBoxImage.Asterisk);
			return;
		}
		bool flag = list.Count == 1 && list[0].Item1.StartsWith("C++", StringComparison.Ordinal);
		string text = (flag ? "cpp" : "cs");
		SaveFileDialog saveFileDialog = new SaveFileDialog
		{
			Title = "Export decompiled source",
			Filter = (flag ? "C++ source (*.cpp)|*.cpp|All files (*.*)|*.*" : "C# source (*.cs)|*.cs|All files (*.*)|*.*"),
			FileName = SanitizeFileName(ScriptName) + "." + text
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
}
