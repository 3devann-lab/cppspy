using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using CppSpy.App.Services;
using CppSpy.Core.Il2Cpp;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;

namespace CppSpy.App.Controls;

public partial class CodeView : UserControl
{
	private sealed class RefColorizer : DocumentColorizingTransformer
	{
		private readonly CodeView _owner;

		public RefColorizer(CodeView owner)
		{
			_owner = owner;
		}

		protected override void ColorizeLine(DocumentLine line)
		{
			SourceDoc doc = _owner._doc;
			if (doc == null)
			{
				return;
			}
			IReadOnlyList<CodeRef> refs = doc.Refs;
			int num = 0;
			int num2 = refs.Count - 1;
			int num3 = refs.Count;
			while (num <= num2)
			{
				int num4 = num + num2 >>> 1;
				if (refs[num4].Start + refs[num4].Length > line.Offset)
				{
					num3 = num4;
					num2 = num4 - 1;
				}
				else
				{
					num = num4 + 1;
				}
			}
			for (int i = num3; i < refs.Count && refs[i].Start < line.EndOffset; i++)
			{
				CodeRef codeRef = refs[i];
				int num5 = Math.Max(codeRef.Start, line.Offset);
				int num6 = Math.Min(codeRef.Start + codeRef.Length, line.EndOffset);
				if (num6 <= num5)
				{
					continue;
				}
				CodeRef? hover = _owner._hover;
				int num7;
				if (hover.HasValue)
				{
					CodeRef valueOrDefault = hover.GetValueOrDefault();
					num7 = ((valueOrDefault == codeRef) ? 1 : 0);
				}
				else
				{
					num7 = 0;
				}
				bool hovered = (byte)num7 != 0;
				Brush brush = RefBrush(codeRef.Kind);
				ChangeLinePart(num5, num6, delegate(VisualLineElement el)
				{
					el.TextRunProperties.SetForegroundBrush(brush);
					if (hovered)
					{
						el.TextRunProperties.SetTextDecorations(TextDecorations.Underline);
					}
				});
			}
		}

		private static Brush RefBrush(RefKind kind)
		{
			Brush result;
			if (ThemeBus.IsDark)
			{
				switch (kind)
				{
				case RefKind.Type:
					result = Palette.DarkType;
					break;
				case RefKind.Method:
				case RefKind.GenericMethod:
					result = Palette.DarkMethod;
					break;
				case RefKind.Field:
				case RefKind.Property:
					result = Palette.DarkField;
					break;
				case RefKind.Event:
					result = Palette.DarkEvent;
					break;
				default:
					result = Palette.DarkAddress;
					break;
				}
				return result;
			}
			switch (kind)
			{
			case RefKind.Type:
				result = Palette.LightType;
				break;
			case RefKind.Method:
			case RefKind.GenericMethod:
				result = Palette.LightMethod;
				break;
			case RefKind.Field:
			case RefKind.Property:
				result = Palette.LightField;
				break;
			case RefKind.Event:
				result = Palette.LightEvent;
				break;
			default:
				result = Palette.LightAddress;
				break;
			}
			return result;
		}
	}

	private static class Palette
	{
		public static readonly Brush DarkType = B(78, 201, 176);

		public static readonly Brush DarkMethod = B(220, 220, 170);

		public static readonly Brush DarkField = B(156, 220, 254);

		public static readonly Brush DarkEvent = B(197, 134, 192);

		public static readonly Brush DarkAddress = B(181, 206, 168);

		public static readonly Brush LightType = B(38, 127, 153);

		public static readonly Brush LightMethod = B(121, 94, 38);

		public static readonly Brush LightField = B(0, 16, 128);

		public static readonly Brush LightEvent = B(175, 0, 219);

		public static readonly Brush LightAddress = B(9, 134, 88);

		private static Brush B(byte r, byte g, byte b)
		{
			SolidColorBrush solidColorBrush = new SolidColorBrush(Color.FromRgb(r, g, b));
			solidColorBrush.Freeze();
			return solidColorBrush;
		}
	}

	private SourceDoc? _doc;

	private CodeRef? _hover;

	private FoldingManager? _folding;

	private readonly RefColorizer _colorizer;

	private string _language = "C#";

	private static readonly string[] KeywordColors = new string[18]
	{
		"ValueTypeKeywords", "ReferenceTypeKeywords", "Keywords", "GotoKeywords", "ContextKeywords", "ExceptionKeywords", "CheckedKeyword", "UnsafeKeywords", "OperatorKeywords", "ParameterModifiers",
		"Modifiers", "Visibility", "NamespaceKeywords", "GetSetAddRemove", "TrueFalse", "TypeKeywords", "ThisOrBaseReference", "NullOrValueKeywords"
	};

	public Func<CodeRef, string?>? TooltipProvider { get; set; }

	public SourceDoc? Document => _doc;

	public string Text => Editor.Text;

	public double CodeFontSize
	{
		get
		{
			return Editor.FontSize;
		}
		set
		{
			Editor.FontSize = Math.Clamp(value, 8.0, 40.0);
		}
	}

	public string Syntax
	{
		get
		{
			return _language;
		}
		set
		{
			_language = value;
			ApplyHighlighting();
		}
	}

	public event Action<CodeRef>? RefActivated;

	public event Action<int>? CaretMoved;

	public CodeView()
	{
		InitializeComponent();
		_colorizer = new RefColorizer(this);
		Editor.TextArea.TextView.LineTransformers.Add(_colorizer);
		Editor.TextArea.Caret.PositionChanged += delegate
		{
			this.CaretMoved?.Invoke(Editor.CaretOffset);
		};
		Editor.TextArea.SelectionCornerRadius = 2.0;
		SearchPanel.Install(Editor);
		Editor.PreviewMouseWheel += OnWheel;
		Editor.TextArea.TextView.MouseMove += OnMouseMove;
		Editor.TextArea.TextView.MouseLeave += delegate
		{
			SetHover(null);
		};
		Editor.TextArea.PreviewMouseLeftButtonDown += OnMouseDown;
		Editor.TextArea.PreviewKeyDown += OnKeyDown;
		base.PreviewKeyUp += delegate(object _, KeyEventArgs e)
		{
			Key key = e.Key;
			if ((uint)(key - 118) <= 1u)
			{
				SetHover(null);
			}
		};
		ThemeBus.Changed += ApplyTheme;
		base.Unloaded += delegate
		{
			ThemeBus.Changed -= ApplyTheme;
		};
		base.Loaded += delegate
		{
			ApplyTheme();
		};
	}

	public void SetDocument(SourceDoc doc)
	{
		_doc = doc;
		Overlay.Visibility = Visibility.Collapsed;
		Editor.Document = new TextDocument(doc.Text);
		InstallFolding();
		Editor.ScrollToHome();
	}

	public void SetText(string text)
	{
		_doc = null;
		Overlay.Visibility = Visibility.Collapsed;
		Editor.Document = new TextDocument(text);
		InstallFolding();
		Editor.ScrollToHome();
	}

	public void ShowMessage(string message)
	{
		_doc = null;
		Editor.Document = new TextDocument();
		Overlay.Text = message;
		Overlay.Visibility = Visibility.Visible;
	}

	public void ScrollToOffset(int offset, bool select = true)
	{
		offset = Math.Clamp(offset, 0, Editor.Document.TextLength);
		DocumentLine lineByOffset = Editor.Document.GetLineByOffset(offset);
		Editor.TextArea.Caret.Offset = lineByOffset.Offset;
		Editor.ScrollTo(lineByOffset.LineNumber, 0);
		Editor.ScrollToVerticalOffset(Math.Max(0.0, Editor.TextArea.TextView.GetVisualTopByDocumentLine(lineByOffset.LineNumber) - base.ActualHeight / 3.0));
		if (select)
		{
			Editor.Select(lineByOffset.Offset, lineByOffset.Length);
		}
	}

	private CodeRef? RefAtMouse(MouseEventArgs e)
	{
		if (_doc == null)
		{
			return null;
		}
		TextViewPosition? positionFromPoint = Editor.GetPositionFromPoint(e.GetPosition(Editor));
		if (!positionFromPoint.HasValue)
		{
			return null;
		}
		int offset = Editor.Document.GetOffset(positionFromPoint.Value.Location);
		return _doc.RefAt(offset);
	}

	private void OnMouseMove(object sender, MouseEventArgs e)
	{
		CodeRef? codeRef = RefAtMouse(e);
		bool flag = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
		SetHover(flag ? codeRef : ((CodeRef?)null));
		Editor.TextArea.TextView.Cursor = ((flag && codeRef.HasValue) ? Cursors.Hand : Cursors.IBeam);
		TextView textView = Editor.TextArea.TextView;
		object toolTip;
		if (codeRef.HasValue)
		{
			CodeRef valueOrDefault = codeRef.GetValueOrDefault();
			toolTip = TooltipProvider?.Invoke(valueOrDefault);
		}
		else
		{
			toolTip = null;
		}
		textView.ToolTip = toolTip;
	}

	private void SetHover(CodeRef? r)
	{
		if (!_hover.Equals(r))
		{
			_hover = r;
			Editor.TextArea.TextView.Redraw();
		}
	}

	private void OnMouseDown(object sender, MouseButtonEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			CodeRef? codeRef = RefAtMouse(e);
			if (codeRef.HasValue)
			{
				CodeRef valueOrDefault = codeRef.GetValueOrDefault();
				e.Handled = true;
				this.RefActivated?.Invoke(valueOrDefault);
			}
		}
	}

	private void OnKeyDown(object sender, KeyEventArgs e)
	{
		if (e.Key == Key.F12)
		{
			CodeRef? codeRef = _doc?.RefAt(Editor.CaretOffset);
			if (codeRef.HasValue)
			{
				CodeRef valueOrDefault = codeRef.GetValueOrDefault();
				e.Handled = true;
				this.RefActivated?.Invoke(valueOrDefault);
				return;
			}
		}
		if (e.Key == Key.OemPlus && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			CodeFontSize += 1.0;
			e.Handled = true;
		}
		else if (e.Key == Key.OemMinus && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			CodeFontSize -= 1.0;
			e.Handled = true;
		}
		else if (e.Key == Key.D0 && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			CodeFontSize = 13.0;
			e.Handled = true;
		}
	}

	private void OnWheel(object sender, MouseWheelEventArgs e)
	{
		if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
		{
			CodeFontSize += ((e.Delta > 0) ? 1 : (-1));
			e.Handled = true;
		}
	}

	private void InstallFolding()
	{
		if (_folding != null)
		{
			FoldingManager.Uninstall(_folding);
		}
		_folding = FoldingManager.Install(Editor.TextArea);
		_folding.UpdateFoldings(BraceFolds(Editor.Document), -1);
	}

	private static IEnumerable<NewFolding> BraceFolds(TextDocument doc)
	{
		List<NewFolding> list = new List<NewFolding>();
		Stack<int> stack = new Stack<int>();
		string text = doc.Text;
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			switch (c)
			{
			case '"':
				i = SkipString(text, i);
				continue;
			case '/':
				if (i + 1 < text.Length && text[i + 1] == '/')
				{
					for (; i < text.Length && text[i] != '\n'; i++)
					{
					}
					continue;
				}
				break;
			}
			switch (c)
			{
			case '{':
				stack.Push(i);
				break;
			case '}':
				if (stack.Count > 0)
				{
					int num = stack.Pop();
					if (doc.GetLineByOffset(num).LineNumber != doc.GetLineByOffset(i).LineNumber)
					{
						list.Add(new NewFolding(num, i + 1));
					}
				}
				break;
			}
		}
		list.Sort((NewFolding a, NewFolding b) => a.StartOffset.CompareTo(b.StartOffset));
		return list;
	}

	private static int SkipString(string t, int i)
	{
		i++;
		while (i < t.Length && t[i] != '\n')
		{
			if (t[i] == '\\')
			{
				i++;
			}
			else if (t[i] == '"')
			{
				return i;
			}
			i++;
		}
		return i;
	}

	private void ApplyTheme()
	{
		ApplyHighlighting();
		Editor.Foreground = (ThemeBus.IsDark ? new SolidColorBrush(Color.FromRgb(220, 220, 220)) : new SolidColorBrush(Color.FromRgb(30, 30, 30)));
		Editor.LineNumbersForeground = new SolidColorBrush(ThemeBus.IsDark ? Color.FromRgb(133, 133, 133) : Color.FromRgb(35, 120, 147));
		Editor.TextArea.TextView.CurrentLineBackground = new SolidColorBrush(ThemeBus.IsDark ? Color.FromArgb(34, byte.MaxValue, byte.MaxValue, byte.MaxValue) : Color.FromArgb(24, 0, 0, 0));
		Editor.TextArea.TextView.CurrentLineBorder = new Pen(Brushes.Transparent, 0.0);
		Editor.TextArea.TextView.Options.HighlightCurrentLine = true;
		Editor.TextArea.SelectionBrush = new SolidColorBrush(ThemeBus.IsDark ? Color.FromArgb(112, 38, 79, 120) : Color.FromArgb(112, 173, 214, byte.MaxValue));
		Editor.TextArea.SelectionForeground = null;
		Editor.TextArea.TextView.Redraw();
	}

	private void ApplyHighlighting()
	{
		IHighlightingDefinition definition = HighlightingManager.Instance.GetDefinition(_language);
		if (definition == null)
		{
			return;
		}
		if (ThemeBus.IsDark)
		{
			Recolor(definition, "Comment", 106, 153, 85);
			Recolor(definition, "String", 206, 145, 120);
			Recolor(definition, "Char", 206, 145, 120);
			Recolor(definition, "Preprocessor", 155, 155, 155);
			Recolor(definition, "Punctuation", 220, 220, 220);
			Recolor(definition, "NumberLiteral", 181, 206, 168);
			string[] keywordColors = KeywordColors;
			foreach (string name in keywordColors)
			{
				Recolor(definition, name, 86, 156, 214);
			}
			Recolor(definition, "MethodCall", 220, 220, 170);
		}
		else
		{
			Recolor(definition, "Comment", 0, 128, 0);
			Recolor(definition, "String", 163, 21, 21);
			Recolor(definition, "Char", 163, 21, 21);
			Recolor(definition, "Preprocessor", 128, 128, 128);
			Recolor(definition, "Punctuation", 30, 30, 30);
			Recolor(definition, "NumberLiteral", 9, 134, 88);
			string[] keywordColors = KeywordColors;
			foreach (string name2 in keywordColors)
			{
				Recolor(definition, name2, 0, 0, byte.MaxValue);
			}
			Recolor(definition, "MethodCall", 116, 83, 31);
		}
		Editor.SyntaxHighlighting = null;
		Editor.SyntaxHighlighting = definition;
	}

	private static void Recolor(IHighlightingDefinition def, string name, byte r, byte g, byte b)
	{
		HighlightingColor namedColor = def.GetNamedColor(name);
		if (namedColor != null)
		{
			namedColor.Foreground = new SimpleHighlightingBrush(Color.FromRgb(r, g, b));
		}
	}
}
