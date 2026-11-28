using System;
using System.Collections.Generic;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class SourceBuilder
{
	private readonly StringBuilder _sb = new StringBuilder();

	private readonly List<CodeRef> _refs = new List<CodeRef>();

	private readonly Dictionary<int, int> _methods = new Dictionary<int, int>();

	private readonly Dictionary<int, int> _types = new Dictionary<int, int>();

	private readonly Dictionary<int, int> _fields = new Dictionary<int, int>();

	private int _indent;

	private bool _atLineStart = true;

	public int Position => _sb.Length;

	public void Indent()
	{
		_indent++;
	}

	public void Unindent()
	{
		_indent = Math.Max(0, _indent - 1);
	}

	private void Pad()
	{
		if (_atLineStart)
		{
			_sb.Append(' ', _indent * 4);
			_atLineStart = false;
		}
	}

	public SourceBuilder Write(string s)
	{
		if (s.Length == 0)
		{
			return this;
		}
		Pad();
		_sb.Append(s);
		return this;
	}

	public SourceBuilder Ref(string text, RefKind kind, int id)
	{
		Pad();
		_refs.Add(new CodeRef(_sb.Length, text.Length, kind, id));
		_sb.Append(text);
		return this;
	}

	public SourceBuilder Line(string s = "")
	{
		if (s.Length > 0)
		{
			Write(s);
		}
		_sb.Append('\n');
		_atLineStart = true;
		return this;
	}

	public void AnchorMethod(int methodIndex)
	{
		Pad();
		_methods[methodIndex] = _sb.Length;
	}

	public void AnchorType(int typeIndex)
	{
		Pad();
		_types[typeIndex] = _sb.Length;
	}

	public void AnchorField(int fieldIndex)
	{
		Pad();
		_fields[fieldIndex] = _sb.Length;
	}

	public SourceDoc Build()
	{
		return new SourceDoc
		{
			Text = _sb.ToString(),
			Refs = _refs,
			MethodAnchors = _methods,
			TypeAnchors = _types,
			FieldAnchors = _fields
		};
	}
}
