using System;
using System.CodeDom.Compiler;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using CppSpy.App.Controls;
using CppSpy.App.Services;
using CppSpy.Core;
using CppSpy.Core.Decompiler;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.App.Documents;

public partial class TypeDocument : UserControl, IDocumentView
{
	private static bool _showBodies = true;

	private static bool _showAnnotations;

	private static bool _showCpp;

	private readonly Workspace _ws;

	private bool _loading;

	private int? _pendingMethod;

	private int? _pendingField;

	public int TypeDef { get; }

	public string Key => $"type:{TypeDef}";

	public string Title => _ws.Il2Cpp.TypeName(TypeDef, full: false);

	public double CodeFontSize
	{
		get
		{
			return Code.CodeFontSize;
		}
		set
		{
			Code.CodeFontSize = value;
		}
	}

	public event Action<CodeRef>? RefActivated;

	public TypeDocument(Workspace ws, int typeDef)
	{
		InitializeComponent();
		_ws = ws;
		TypeDef = typeDef;
		Code.TooltipProvider = (CodeRef r) => RefInfo.Describe(_ws, r);
		Code.RefActivated += delegate(CodeRef r)
		{
			this.RefActivated?.Invoke(r);
		};
		Code.CodeFontSize = 13.0;
		BodyToggle.IsChecked = _showBodies;
		AnnotToggle.IsChecked = _showAnnotations;
		CsBtn.IsChecked = !_showCpp;
		CppBtn.IsChecked = _showCpp;
		Render();
	}

	public void RefreshContent()
	{
		Render();
	}

	public void SetDialect(bool cpp)
	{
		CsBtn.IsChecked = !cpp;
		CppBtn.IsChecked = cpp;
		_showCpp = cpp;
		Render();
	}

	public void ScrollToMethod(int methodIndex)
	{
		SourceDoc? document = Code.Document;
		if (document != null && document.MethodAnchors.TryGetValue(methodIndex, out var value))
		{
			Code.ScrollToOffset(value);
		}
		else
		{
			_pendingMethod = methodIndex;
		}
	}

	public void ScrollToField(int fieldIndex)
	{
		SourceDoc? document = Code.Document;
		if (document != null && document.FieldAnchors.TryGetValue(fieldIndex, out var value))
		{
			Code.ScrollToOffset(value);
		}
		else
		{
			_pendingField = fieldIndex;
		}
	}

	private void OnOptionChanged(object sender, RoutedEventArgs e)
	{
		_showBodies = BodyToggle.IsChecked == true;
		_showAnnotations = AnnotToggle.IsChecked == true;
		if (base.IsLoaded && !_loading)
		{
			Render();
		}
	}

	private void OnDialectChanged(object sender, RoutedEventArgs e)
	{
		bool flag = sender == CppBtn;
		CsBtn.IsChecked = !flag;
		CppBtn.IsChecked = flag;
		_showCpp = flag;
		if (base.IsLoaded && !_loading)
		{
			Render();
		}
	}

	private void Render()
	{
		Il2CppProgram il2Cpp = _ws.Il2Cpp;
		if (il2Cpp == null)
		{
			Code.ShowMessage("No IL2CPP metadata is attached.");
			return;
		}
		_loading = true;
		try
		{
			bool valueOrDefault = BodyToggle.IsChecked == true;
			AnnotToggle.IsEnabled = !_showCpp;
			SourceDoc document;
			if (_showCpp)
			{
				MethodDecompiler decompiler = _ws.Decompiler;
				if (decompiler == null)
				{
					Code.ShowMessage("No metadata is attached.");
					return;
				}
				CppWriter cppWriter = new CppWriter(il2Cpp, decompiler);
				if (valueOrDefault)
				{
					decompiler.BeginDocument(TimeSpan.FromSeconds(6L));
				}
				try
				{
					document = cppWriter.WriteType(TypeDef, valueOrDefault);
				}
				finally
				{
					decompiler.EndDocument();
				}
			}
			else
			{
				CSharpOptions cSharpOptions = _ws.CSharpOptions;
				cSharpOptions.Annotations = AnnotToggle.IsChecked == true;
				CSharpWriter cSharpWriter = new CSharpWriter(il2Cpp, new CSharpOptions
				{
					Annotations = cSharpOptions.Annotations,
					ShowAccessorMethods = cSharpOptions.ShowAccessorMethods,
					BodyWriter = (valueOrDefault ? cSharpOptions.BodyWriter : null)
				});
				if (valueOrDefault)
				{
					_ws.Decompiler?.BeginDocument(TimeSpan.FromSeconds(6L));
				}
				try
				{
					document = cSharpWriter.WriteType(TypeDef);
				}
				finally
				{
					_ws.Decompiler?.EndDocument();
				}
			}
			Code.SetDocument(document);
			TypeInfo typeInfo = il2Cpp.Types[TypeDef];
			string text = ((typeInfo.ImageIndex >= 0) ? il2Cpp.Images[typeInfo.ImageIndex].ShortName : "");
			Info.Text = il2Cpp.TypeName(TypeDef) + "   ·   " + text;
			int? pendingMethod = _pendingMethod;
			if (pendingMethod.HasValue)
			{
				int valueOrDefault2 = pendingMethod.GetValueOrDefault();
				_pendingMethod = null;
				ScrollToMethod(valueOrDefault2);
			}
			pendingMethod = _pendingField;
			if (pendingMethod.HasValue)
			{
				int valueOrDefault3 = pendingMethod.GetValueOrDefault();
				_pendingField = null;
				ScrollToField(valueOrDefault3);
			}
		}
		finally
		{
			_loading = false;
		}
	}
}
