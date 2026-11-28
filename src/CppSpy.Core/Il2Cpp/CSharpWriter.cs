using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class CSharpWriter
{
	private sealed class UsingComparer : IComparer<string>
	{
		public static readonly UsingComparer Instance = new UsingComparer();

		public int Compare(string? a, string? b)
		{
			bool flag = a.StartsWith("System", StringComparison.Ordinal);
			bool flag2 = b.StartsWith("System", StringComparison.Ordinal);
			if (flag == flag2)
			{
				return string.CompareOrdinal(a, b);
			}
			if (!flag)
			{
				return 1;
			}
			return -1;
		}
	}

	private readonly Il2CppProgram _p;

	private readonly CSharpOptions _o;

	private readonly Constants _consts;

	private SourceBuilder _sb = new SourceBuilder();

	private HashSet<string> _qualify = new HashSet<string>();

	private readonly Dictionary<string, HashSet<string>> _simpleNames = new Dictionary<string, HashSet<string>>();

	private readonly HashSet<string> _usings = new HashSet<string>();

	private string _currentNamespace = "";

	private bool _collect;

	private SortedSet<string> _pendingUsings = new SortedSet<string>();

	public Constants Constants => _consts;

	public CSharpWriter(Il2CppProgram program, CSharpOptions? options = null)
	{
		_p = program;
		_o = options ?? new CSharpOptions();
		_consts = new Constants(program);
	}

	public SourceDoc WriteType(int typeDef)
	{
		_simpleNames.Clear();
		_usings.Clear();
		_qualify = new HashSet<string>();
		_collect = true;
		_sb = new SourceBuilder();
		EmitTypeFile(typeDef, includeUsings: false);
		foreach (var (item, hashSet2) in _simpleNames)
		{
			if (hashSet2.Count > 1)
			{
				_qualify.Add(item);
			}
		}
		SortedSet<string> pendingUsings = new SortedSet<string>(_usings.Where((string u) => u.Length > 0 && u != _p.Types[typeDef].Namespace), UsingComparer.Instance);
		_collect = false;
		_sb = new SourceBuilder();
		_pendingUsings = pendingUsings;
		EmitTypeFile(typeDef, includeUsings: true);
		return _sb.Build();
	}

	public SourceDoc WriteMethod(int methodIndex)
	{
		MethodInfo m = _p.Methods[methodIndex];
		_simpleNames.Clear();
		_usings.Clear();
		_qualify = new HashSet<string>();
		_collect = true;
		_sb = new SourceBuilder();
		EmitMethodFile(m);
		foreach (var (item, hashSet2) in _simpleNames)
		{
			if (hashSet2.Count > 1)
			{
				_qualify.Add(item);
			}
		}
		_collect = false;
		_sb = new SourceBuilder();
		EmitMethodFile(m);
		return _sb.Build();
	}

	private void EmitMethodFile(MethodInfo m)
	{
		TypeInfo typeInfo = _p.Types[m.TypeIndex];
		_currentNamespace = typeInfo.Namespace;
		string text = ((typeInfo.ImageIndex >= 0) ? _p.Images[typeInfo.ImageIndex].Name : "");
		_sb.Write("// ");
		WriteType(new TypeRef
		{
			Code = (byte)(typeInfo.IsValueType ? 17 : 18),
			TypeDef = m.TypeIndex
		});
		_sb.Line((text.Length > 0) ? ("  (" + text + ")") : "");
		EmitMethod(m.TypeIndex, m);
	}

	public void WriteTypeRef(TypeRef t)
	{
		WriteType(t);
	}

	private void EmitTypeFile(int typeDef, bool includeUsings)
	{
		TypeInfo typeInfo = _p.Types[typeDef];
		ImageInfo imageInfo = ((typeInfo.ImageIndex >= 0) ? _p.Images[typeInfo.ImageIndex] : null);
		if (_o.Annotations && _o.EmitHeader)
		{
			if (imageInfo != null)
			{
				_sb.Line("// " + imageInfo.Name);
			}
			_sb.Line($"// Token: 0x{typeInfo.Def.Token:X8}  TypeDefIndex: {typeDef}");
		}
		if (includeUsings && _o.EmitUsings && _pendingUsings.Count > 0)
		{
			foreach (string pendingUsing in _pendingUsings)
			{
				_sb.Line("using " + pendingUsing + ";");
			}
			_sb.Line();
		}
		_currentNamespace = typeInfo.Namespace;
		List<int> list = new List<int>();
		for (int num = typeDef; num >= 0; num = _p.Types[num].DeclaringIndex)
		{
			list.Insert(0, num);
		}
		int num2 = list[0];
		string text = _p.Types[num2].Namespace;
		if (text.Length > 0)
		{
			_sb.Line("namespace " + text);
			_sb.Line("{");
			_sb.Indent();
		}
		EmitType(num2, list, 0);
		if (text.Length > 0)
		{
			_sb.Unindent();
			_sb.Line("}");
		}
	}

	private void EmitType(int typeDef, List<int>? onlyPathTo, int depth)
	{
		TypeInfo typeInfo = _p.Types[typeDef];
		TypeDef def = typeInfo.Def;
		_sb.AnchorType(typeDef);
		bool isDelegate;
		string text = Kind(typeInfo, out isDelegate);
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append(TypeModifiers(typeInfo, text));
		if (isDelegate)
		{
			EmitDelegate(typeDef, stringBuilder.ToString());
			return;
		}
		_sb.Write(stringBuilder.ToString());
		_sb.Write(text + " ");
		_sb.Ref(DisplayNameWithParams(typeDef), RefKind.Type, typeDef);
		List<Action> list = new List<Action>();
		if (text == "enum")
		{
			string u = _consts.UnderlyingCode(typeDef) switch
			{
				5 => "byte", 
				4 => "sbyte", 
				6 => "short", 
				7 => "ushort", 
				9 => "uint", 
				10 => "long", 
				11 => "ulong", 
				_ => "int", 
			};
			if (u != "int")
			{
				list.Add(delegate
				{
					_sb.Write(u);
				});
			}
		}
		else if (def.ParentIndex >= 0 && text == "class")
		{
			TypeRef parent = _p.TypeTable.Get(def.ParentIndex);
			if (parent.Code != 28 && !IsSystem(parent, "Object"))
			{
				list.Add(delegate
				{
					WriteType(parent);
				});
			}
		}
		for (int num = 0; num < def.InterfacesCount; num++)
		{
			int num2 = def.InterfacesStart + num;
			if (num2 >= 0 && num2 < _p.Meta.Interfaces.Length)
			{
				TypeRef it = _p.TypeTable.Get(_p.Meta.Interfaces[num2]);
				list.Add(delegate
				{
					WriteType(it);
				});
			}
		}
		if (list.Count > 0)
		{
			_sb.Write(" : ");
			for (int num3 = 0; num3 < list.Count; num3++)
			{
				if (num3 > 0)
				{
					_sb.Write(", ");
				}
				list[num3]();
			}
		}
		WriteConstraints(typeDef);
		_sb.Line();
		_sb.Line("{");
		_sb.Indent();
		if (text == "enum")
		{
			EmitEnumBody(typeDef);
		}
		else
		{
			EmitMembers(typeDef, onlyPathTo, depth);
		}
		_sb.Unindent();
		_sb.Line("}");
	}

	private void EmitDelegate(int typeDef, string modifiers)
	{
		MethodInfo methodInfo = (from i in _p.TypeMethods(typeDef)
			select _p.Methods[i]).FirstOrDefault((MethodInfo m) => m.Name == "Invoke");
		_sb.Write(modifiers.Replace("sealed ", "")).Write("delegate ");
		if (methodInfo == null)
		{
			_sb.Ref(DisplayNameWithParams(typeDef), RefKind.Type, typeDef).Line("();");
			return;
		}
		WriteType(_p.TypeTable.Get(methodInfo.Def.ReturnType));
		_sb.Write(" ").Ref(DisplayNameWithParams(typeDef), RefKind.Type, typeDef).Write("(");
		WriteParameters(methodInfo);
		_sb.Write(")");
		WriteConstraints(typeDef);
		_sb.Line(";");
	}

	private void EmitEnumBody(int typeDef)
	{
		TypeDef typeDef2 = _p.Meta.Types[typeDef];
		TypeRef type = new TypeRef
		{
			Code = _consts.UnderlyingCode(typeDef)
		};
		for (int i = 0; i < typeDef2.FieldCount; i++)
		{
			int num = typeDef2.FieldStart + i;
			if ((_p.FieldAttributes(num) & 0x40) == 0)
			{
				continue;
			}
			_sb.AnchorField(num);
			_sb.Ref(_p.FieldDisplayName(num), RefKind.Field, num);
			if (_consts.TryFieldDefault(num, out var def))
			{
				object obj = _consts.Read(type, def.DataIndex);
				if (obj != null)
				{
					_sb.Write(" = " + _consts.Format(type, obj));
				}
			}
			_sb.Line(",");
		}
	}

	private void EmitMembers(int typeDef, List<int>? onlyPathTo, int depth)
	{
		TypeInfo typeInfo = _p.Types[typeDef];
		TypeDef def = typeInfo.Def;
		bool first = true;
		List<int> list = _p.TypeFields(typeDef).ToList();
		if (list.Count > 0 && _o.Annotations)
		{
			Gap();
			_sb.Line("// Fields");
		}
		else if (list.Count > 0)
		{
			Gap();
		}
		int num = 0;
		foreach (int item in list)
		{
			EmitField(typeDef, item, num++);
		}
		HashSet<int> accessors = new HashSet<int>();
		List<int> list2 = (from i in Enumerable.Range(def.PropertyStart, def.PropertyCount)
			where i >= 0 && i < _p.Meta.Properties.Length
			select i).ToList();
		if (list2.Count > 0)
		{
			Gap();
			if (_o.Annotations)
			{
				_sb.Line("// Properties");
			}
		}
		foreach (int item2 in list2)
		{
			EmitProperty(typeDef, item2, accessors);
		}
		List<int> list3 = (from i in Enumerable.Range(def.EventStart, def.EventCount)
			where i >= 0 && i < _p.Meta.Events.Length
			select i).ToList();
		if (list3.Count > 0)
		{
			Gap();
			if (_o.Annotations)
			{
				_sb.Line("// Events");
			}
		}
		foreach (int item3 in list3)
		{
			EmitEvent(typeDef, item3, accessors);
		}
		List<int> list4 = (from i in _p.TypeMethods(typeDef)
			where i >= 0 && i < _p.Methods.Length && (_o.ShowAccessorMethods || !accessors.Contains(i))
			select i).ToList();
		if (list4.Count > 0)
		{
			Gap();
			if (_o.Annotations)
			{
				_sb.Line("// Methods");
			}
		}
		bool flag = true;
		foreach (int item4 in list4)
		{
			if (!flag)
			{
				_sb.Line();
			}
			flag = false;
			EmitMethod(typeDef, _p.Methods[item4]);
		}
		if (typeInfo.Nested.Count <= 0)
		{
			return;
		}
		foreach (int item5 in typeInfo.Nested)
		{
			if ((onlyPathTo == null || depth + 1 >= onlyPathTo.Count || onlyPathTo[depth + 1] == item5) && (onlyPathTo == null || depth + 1 < onlyPathTo.Count || depth <= 0))
			{
				Gap();
				EmitType(item5, onlyPathTo, depth + 1);
			}
		}
		void Gap()
		{
			if (!first)
			{
				_sb.Line();
			}
			first = false;
		}
	}

	private void EmitField(int typeDef, int fi, int indexInType)
	{
		FieldDef fieldDef = _p.Meta.Fields[fi];
		ushort num = _p.FieldAttributes(fi);
		bool flag = (num & 0x10) != 0;
		bool flag2 = (num & 0x40) != 0;
		bool flag3 = (num & 0x20) != 0;
		TypeRef typeRef = _p.TypeTable.Get(fieldDef.TypeIndex);
		_sb.AnchorField(fi);
		_sb.Write(FieldAccess(num));
		if (flag2)
		{
			_sb.Write("const ");
		}
		else
		{
			if (flag)
			{
				_sb.Write("static ");
			}
			if (flag3)
			{
				_sb.Write("readonly ");
			}
		}
		WriteType(typeRef);
		string text = _p.FieldDisplayName(fi);
		_sb.Write(" ").Ref(text, RefKind.Field, fi);
		if (flag2 && _consts.TryFieldDefault(fi, out var def))
		{
			_sb.Write(" = " + _consts.Format(typeRef, _consts.Read(typeRef, def.DataIndex)));
		}
		_sb.Write(";");
		List<string> list = new List<string>();
		if (_o.Annotations && !flag && !flag2 && _p.Meta.Types[typeDef].GenericContainerIndex < 0)
		{
			int num2 = _p.FieldOffset(typeDef, indexInType);
			if (num2 >= 0 && _p.Types[typeDef].IsValueType)
			{
				num2 = Math.Max(0, num2 - 16);
			}
			if (num2 >= 0)
			{
				list.Add($"0x{num2:X}");
			}
		}
		string text2 = _p.Meta.GetString(fieldDef.NameIndex);
		if (text != text2)
		{
			list.Add("was " + text2);
		}
		if (list.Count > 0)
		{
			_sb.Write(" // " + string.Join(", ", list));
		}
		_sb.Line();
	}

	private static string FieldAccess(ushort attrs)
	{
		return (attrs & 7) switch
		{
			1 => "private ", 
			2 => "private protected ", 
			3 => "internal ", 
			4 => "protected ", 
			5 => "protected internal ", 
			6 => "public ", 
			_ => "", 
		};
	}

	private void EmitProperty(int typeDef, int pi, HashSet<int> accessors)
	{
		PropertyDef propertyDef = _p.Meta.Properties[pi];
		TypeDef typeDef2 = _p.Meta.Types[typeDef];
		MethodInfo methodInfo = ((propertyDef.Get >= 0) ? MethodAt(typeDef2.MethodStart + propertyDef.Get) : null);
		MethodInfo methodInfo2 = ((propertyDef.Set >= 0) ? MethodAt(typeDef2.MethodStart + propertyDef.Set) : null);
		if (methodInfo != null)
		{
			accessors.Add(methodInfo.Index);
		}
		if (methodInfo2 != null)
		{
			accessors.Add(methodInfo2.Index);
		}
		MethodInfo methodInfo3 = methodInfo ?? methodInfo2;
		if (methodInfo3 == null)
		{
			return;
		}
		TypeRef t = ((methodInfo != null) ? _p.TypeTable.Get(methodInfo.Def.ReturnType) : LastParamType(methodInfo2));
		bool num = (methodInfo != null && methodInfo.Def.ParameterCount > 0) || (methodInfo == null && methodInfo2 != null && methodInfo2.Def.ParameterCount > 1);
		if (_o.Annotations)
		{
			WriteOffsets(methodInfo3);
		}
		_sb.AnchorMethod(methodInfo3.Index);
		_sb.Write(MethodModifiers(methodInfo3, typeDef, forProperty: true));
		WriteType(t);
		_sb.Write(" ");
		string text = _p.Meta.GetString(propertyDef.NameIndex);
		if (num)
		{
			if (text.EndsWith(".Item", StringComparison.Ordinal))
			{
				SourceBuilder sb = _sb;
				string text2 = text;
				sb.Write(text2.Substring(0, text2.Length - 4));
			}
			_sb.Write("this[");
			WriteParameters(methodInfo ?? methodInfo2, methodInfo == null);
			_sb.Write("]");
		}
		else
		{
			_sb.Ref(text, RefKind.Property, pi);
		}
		_sb.Write(" { ");
		if (methodInfo != null)
		{
			_sb.Ref(AccessorAccess(methodInfo, methodInfo3) + "get", RefKind.Method, methodInfo.Index).Write("; ");
		}
		if (methodInfo2 != null)
		{
			_sb.Ref(AccessorAccess(methodInfo2, methodInfo3) + "set", RefKind.Method, methodInfo2.Index).Write("; ");
		}
		_sb.Line("}");
	}

	private string AccessorAccess(MethodInfo accessor, MethodInfo rep)
	{
		if (accessor == rep || (accessor.Def.Flags & 7) == (rep.Def.Flags & 7))
		{
			return "";
		}
		string text = MethodAccess(accessor.Def.Flags).TrimEnd();
		if (text == null || text.Length <= 0)
		{
			return "";
		}
		return text + " ";
	}

	private void EmitEvent(int typeDef, int ei, HashSet<int> accessors)
	{
		EventDef eventDef = _p.Meta.Events[ei];
		TypeDef typeDef2 = _p.Meta.Types[typeDef];
		MethodInfo methodInfo = ((eventDef.Add >= 0) ? MethodAt(typeDef2.MethodStart + eventDef.Add) : null);
		MethodInfo methodInfo2 = ((eventDef.Remove >= 0) ? MethodAt(typeDef2.MethodStart + eventDef.Remove) : null);
		if (methodInfo != null)
		{
			accessors.Add(methodInfo.Index);
		}
		if (methodInfo2 != null)
		{
			accessors.Add(methodInfo2.Index);
		}
		MethodInfo methodInfo3 = methodInfo ?? methodInfo2;
		if (eventDef.Raise >= 0)
		{
			MethodInfo methodInfo4 = MethodAt(typeDef2.MethodStart + eventDef.Raise);
			if (methodInfo4 != null)
			{
				accessors.Add(methodInfo4.Index);
			}
		}
		if (methodInfo3 != null)
		{
			if (_o.Annotations)
			{
				WriteOffsets(methodInfo3);
			}
			_sb.AnchorMethod(methodInfo3.Index);
			_sb.Write(MethodModifiers(methodInfo3, typeDef, forProperty: true)).Write("event ");
			WriteType(_p.TypeTable.Get(eventDef.TypeIndex));
			_sb.Write(" ").Ref(_p.Meta.GetString(eventDef.NameIndex), RefKind.Event, ei).Line(";");
		}
	}

	private MethodInfo? MethodAt(int index)
	{
		if (index < 0 || index >= _p.Methods.Length)
		{
			return null;
		}
		return _p.Methods[index];
	}

	private TypeRef LastParamType(MethodInfo m)
	{
		if (m.Def.ParameterCount != 0)
		{
			return _p.TypeTable.Get(_p.Meta.Parameters[m.Def.ParameterStart + m.Def.ParameterCount - 1].TypeIndex);
		}
		return _p.TypeTable.Get(m.Def.ReturnType);
	}

	private void EmitMethod(int typeDef, MethodInfo m)
	{
		MethodDef def = m.Def;
		bool isInterface = _p.Types[typeDef].IsInterface;
		if (_o.Annotations)
		{
			WriteOffsets(m);
		}
		_sb.AnchorMethod(m.Index);
		string s = MethodModifiers(m, typeDef, forProperty: false);
		bool num = m.Name == ".ctor";
		bool flag = m.Name == ".cctor";
		bool flag2 = m.Name == "Finalize" && def.ParameterCount == 0 && !isInterface;
		_sb.Write(s);
		if (flag)
		{
			_sb.Write("static ");
		}
		if (num || flag)
		{
			_sb.Ref(_p.Types[typeDef].Name, RefKind.Method, m.Index);
		}
		else if (flag2)
		{
			_sb.Ref("~" + _p.Types[typeDef].Name, RefKind.Method, m.Index);
		}
		else
		{
			WriteType(_p.TypeTable.Get(def.ReturnType));
			_sb.Write(" ");
			_sb.Ref(m.Name, RefKind.Method, m.Index);
			IReadOnlyList<string> readOnlyList = _p.MethodGenericParams(m);
			if (readOnlyList.Count > 0)
			{
				_sb.Write("<" + string.Join(", ", readOnlyList) + ">");
			}
		}
		_sb.Write("(");
		WriteParameters(m);
		_sb.Write(")");
		WriteMethodConstraints(m);
		Func<MethodInfo, SourceBuilder, CSharpWriter, bool> bodyWriter = _o.BodyWriter;
		if (bodyWriter != null && !m.IsAbstract && (!isInterface || m.IsStatic))
		{
			_sb.Line();
			if (!bodyWriter(m, _sb, this))
			{
				_sb.Line("{ }");
			}
			return;
		}
		IReadOnlyList<string> readOnlyList2 = _o.BodyProvider?.Invoke(m);
		if (m.IsAbstract || (isInterface && !m.IsStatic && readOnlyList2 == null))
		{
			_sb.Line(";");
			return;
		}
		if (readOnlyList2 == null)
		{
			_sb.Line(" { }");
			return;
		}
		_sb.Line();
		_sb.Line("{");
		_sb.Indent();
		foreach (string item in readOnlyList2)
		{
			_sb.Line(item);
		}
		_sb.Unindent();
		_sb.Line("}");
	}

	private void WriteOffsets(MethodInfo m)
	{
		if (m.Address != 0L)
		{
			ulong value = m.Address - _p.Image.BaseAddr;
			_sb.Line($"// RVA: 0x{value:X}  VA: 0x{m.Address:X}  Token: 0x{m.Def.Token:X8}  Slot: {((m.Def.Slot == ushort.MaxValue) ? "-" : m.Def.Slot.ToString(CultureInfo.InvariantCulture))}");
		}
		else
		{
			_sb.Line($"// RVA: -1  Token: 0x{m.Def.Token:X8}");
		}
	}

	private static string MethodAccess(ushort flags)
	{
		return (flags & 7) switch
		{
			1 => "private ", 
			2 => "private protected ", 
			3 => "internal ", 
			4 => "protected ", 
			5 => "protected internal ", 
			6 => "public ", 
			_ => "", 
		};
	}

	private string MethodModifiers(MethodInfo m, int typeDef, bool forProperty)
	{
		TypeInfo obj = _p.Types[typeDef];
		ushort flags = m.Def.Flags;
		if (obj.IsInterface)
		{
			if ((flags & 0x10) == 0)
			{
				return "";
			}
			return "static ";
		}
		StringBuilder stringBuilder = new StringBuilder(MethodAccess(flags));
		if (m.Name.Contains('.') && m.Name != ".ctor" && m.Name != ".cctor")
		{
			stringBuilder.Clear();
		}
		bool num = (flags & 0x10) != 0;
		bool flag = (flags & 0x40) != 0;
		bool flag2 = (flags & 0x400) != 0;
		bool flag3 = (flags & 0x100) != 0;
		bool flag4 = (flags & 0x20) != 0;
		if (num && m.Name != ".cctor")
		{
			stringBuilder.Append("static ");
		}
		else if (flag2)
		{
			stringBuilder.Append("abstract ");
		}
		else if (flag)
		{
			if (flag4 && !flag3)
			{
				stringBuilder.Append("sealed override ");
			}
			else if (!flag3)
			{
				stringBuilder.Append("override ");
			}
			else if (!flag4)
			{
				stringBuilder.Append("virtual ");
			}
		}
		if ((m.Def.IFlags & 0x1000) != 0 && !forProperty)
		{
			stringBuilder.Append("extern ");
		}
		return stringBuilder.ToString();
	}

	private void WriteParameters(MethodInfo m, bool skipLast = false)
	{
		int num = (int)m.Def.ParameterCount - (skipLast ? 1 : 0);
		for (int i = 0; i < num; i++)
		{
			int num2 = m.Def.ParameterStart + i;
			if (num2 >= 0 && num2 < _p.Meta.Parameters.Length)
			{
				ParamDef paramDef = _p.Meta.Parameters[num2];
				TypeRef typeRef = _p.TypeTable.Get(paramDef.TypeIndex);
				ushort num3 = _p.ParamAttrs(num2);
				if (i > 0)
				{
					_sb.Write(", ");
				}
				if (typeRef.ByRef)
				{
					_sb.Write(((num3 & 2) != 0 && (num3 & 1) == 0) ? "out " : (((num3 & 1) != 0 && (num3 & 2) == 0) ? "in " : "ref "));
				}
				WriteType(typeRef, ignoreByRef: true);
				_sb.Write(" " + SafeIdentifier(_p.Meta.GetString(paramDef.NameIndex)));
				if (_consts.TryParamDefault(num2, out var def) && (num3 & 0x1000) != 0)
				{
					_sb.Write(" = " + _consts.Format(typeRef, _consts.Read(typeRef, def.DataIndex)));
				}
				continue;
			}
			break;
		}
	}

	private static string SafeIdentifier(string name)
	{
		if (name.Length != 0)
		{
			return name;
		}
		return "_";
	}

	private void WriteConstraints(int typeDef)
	{
		foreach (TypeTable.Level item in _p.TypeTable.Chain(typeDef).Skip(0).TakeLast(1))
		{
			for (int i = 0; i < item.OwnCount; i++)
			{
				WriteConstraint(item.ParamStart + i);
			}
		}
	}

	private void WriteMethodConstraints(MethodInfo m)
	{
		if (m.Def.GenericContainerIndex >= 0 && m.Def.GenericContainerIndex < _p.Meta.GenericContainers.Length)
		{
			GenericContainerDef genericContainerDef = _p.Meta.GenericContainers[m.Def.GenericContainerIndex];
			for (int i = 0; i < genericContainerDef.TypeArgc; i++)
			{
				WriteConstraint(genericContainerDef.GenericParameterStart + i);
			}
		}
	}

	private void WriteConstraint(int gp)
	{
		if (gp < 0 || gp >= _p.Meta.GenericParams.Length)
		{
			return;
		}
		GenericParamDef genericParamDef = _p.Meta.GenericParams[gp];
		List<Action> list = new List<Action>();
		if ((genericParamDef.Flags & 4) != 0)
		{
			list.Add(delegate
			{
				_sb.Write("class");
			});
		}
		if ((genericParamDef.Flags & 8) != 0)
		{
			list.Add(delegate
			{
				_sb.Write("struct");
			});
		}
		for (int num = 0; num < genericParamDef.ConstraintsCount; num++)
		{
			int num2 = genericParamDef.ConstraintsStart + num;
			if (num2 < 0 || num2 >= _p.Meta.GenericConstraints.Length)
			{
				continue;
			}
			TypeRef ct = _p.TypeTable.Get(_p.Meta.GenericConstraints[num2]);
			if (!IsSystem(ct, "ValueType") || (genericParamDef.Flags & 8) == 0)
			{
				list.Add(delegate
				{
					WriteType(ct);
				});
			}
		}
		if ((genericParamDef.Flags & 0x10) != 0 && (genericParamDef.Flags & 8) == 0)
		{
			list.Add(delegate
			{
				_sb.Write("new()");
			});
		}
		if (list.Count == 0)
		{
			return;
		}
		_sb.Write(" where " + _p.Meta.GetString(genericParamDef.NameIndex) + " : ");
		for (int num3 = 0; num3 < list.Count; num3++)
		{
			if (num3 > 0)
			{
				_sb.Write(", ");
			}
			list[num3]();
		}
	}

	private string DisplayNameWithParams(int typeDef)
	{
		List<TypeTable.Level> list = _p.TypeTable.Chain(typeDef);
		TypeTable.Level level = list[list.Count - 1];
		StringBuilder stringBuilder = new StringBuilder(level.Name);
		if (level.OwnCount > 0)
		{
			stringBuilder.Append('<');
			for (int i = 0; i < level.OwnCount; i++)
			{
				if (i > 0)
				{
					stringBuilder.Append(", ");
				}
				int num = level.ParamStart + i;
				string value = ((num >= 0 && num < _p.Meta.GenericParams.Length) ? _p.Meta.GetString(_p.Meta.GenericParams[num].NameIndex) : "T");
				int num2 = ((num >= 0 && num < _p.Meta.GenericParams.Length) ? _p.Meta.GenericParams[num].Flags : 0);
				stringBuilder.Append(((num2 & 3) == 1) ? "out " : (((num2 & 3) == 2) ? "in " : "")).Append(value);
			}
			stringBuilder.Append('>');
		}
		return stringBuilder.ToString();
	}

	private string Kind(TypeInfo t, out bool isDelegate)
	{
		isDelegate = false;
		if (t.IsInterface)
		{
			return "interface";
		}
		if (t.IsEnum)
		{
			return "enum";
		}
		if (t.IsValueType)
		{
			return "struct";
		}
		if (t.Def.ParentIndex >= 0 && IsSystem(_p.TypeTable.Get(t.Def.ParentIndex), "MulticastDelegate"))
		{
			isDelegate = true;
			return "delegate";
		}
		return "class";
	}

	private string TypeModifiers(TypeInfo t, string kind)
	{
		uint flags = t.Def.Flags;
		string value;
		switch (flags & 7)
		{
		case 1u:
		case 2u:
			value = "public ";
			break;
		case 3u:
			value = "private ";
			break;
		case 4u:
			value = "protected ";
			break;
		case 5u:
			value = "internal ";
			break;
		case 6u:
			value = "private protected ";
			break;
		case 7u:
			value = "protected internal ";
			break;
		default:
			value = "internal ";
			break;
		}
		StringBuilder stringBuilder = new StringBuilder(value);
		if (kind == "class")
		{
			bool flag = (flags & 0x80) != 0;
			bool flag2 = (flags & 0x100) != 0;
			if (flag && flag2)
			{
				stringBuilder.Append("static ");
			}
			else if (flag)
			{
				stringBuilder.Append("abstract ");
			}
			else if (flag2)
			{
				stringBuilder.Append("sealed ");
			}
		}
		else if (kind == "delegate")
		{
			stringBuilder.Append("sealed ");
		}
		return stringBuilder.ToString();
	}

	private bool IsSystem(TypeRef t, string name)
	{
		if (t.TypeDef >= 0 && t.TypeDef < _p.Types.Length && _p.Types[t.TypeDef].Namespace == "System")
		{
			return _p.Types[t.TypeDef].Name == name;
		}
		return false;
	}

	private void WriteType(TypeRef t, bool ignoreByRef = false)
	{
		if (t.ByRef && !ignoreByRef)
		{
			_sb.Write("ref ");
		}
		switch (t.Code)
		{
		case 17:
		case 18:
		{
			if (t.TypeDef < 0 || t.TypeDef >= _p.Types.Length)
			{
				_sb.Write("?");
				break;
			}
			string text = TryKeyword(t.TypeDef);
			if (text != null)
			{
				_sb.Write(text);
			}
			else
			{
				WriteTypeName(t.TypeDef, Array.Empty<TypeRef>());
			}
			break;
		}
		case 21:
			if (t.TypeDef < 0 || t.TypeDef >= _p.Types.Length)
			{
				_sb.Write("?");
			}
			else if (IsNullable(t.TypeDef) && t.Args.Length == 1)
			{
				WriteType(t.Args[0]);
				_sb.Write("?");
			}
			else
			{
				WriteTypeName(t.TypeDef, t.Args);
			}
			break;
		case 29:
			WriteType(t.Element);
			_sb.Write("[]");
			break;
		case 20:
			WriteType(t.Element);
			_sb.Write("[" + new string(',', t.Rank - 1) + "]");
			break;
		case 15:
			WriteType(t.Element);
			_sb.Write("*");
			break;
		default:
			_sb.Write(_p.TypeTable.BareName(t));
			break;
		}
	}

	private bool IsNullable(int typeDef)
	{
		if (_p.Types[typeDef].Namespace == "System")
		{
			return _p.Types[typeDef].Name == "Nullable";
		}
		return false;
	}

	private string? TryKeyword(int typeDef)
	{
		TypeInfo typeInfo = _p.Types[typeDef];
		if (typeInfo.Namespace != "System")
		{
			return null;
		}
		return typeInfo.Name switch
		{
			"Object" => "object", 
			"String" => "string", 
			"Boolean" => "bool", 
			"Byte" => "byte", 
			"SByte" => "sbyte", 
			"Int16" => "short", 
			"UInt16" => "ushort", 
			"Int32" => "int", 
			"UInt32" => "uint", 
			"Int64" => "long", 
			"UInt64" => "ulong", 
			"Single" => "float", 
			"Double" => "double", 
			"Char" => "char", 
			"Void" => "void", 
			"Decimal" => "decimal", 
			_ => null, 
		};
	}

	private void WriteTypeName(int typeDef, TypeRef[] args)
	{
		List<TypeTable.Level> list = _p.TypeTable.Chain(typeDef);
		string text = _p.Types[list[0].TypeDef].Namespace;
		string text2 = list[0].Name + "`" + list[0].OwnCount;
		string text3 = "";
		if (_collect)
		{
			if (!_simpleNames.TryGetValue(text2, out HashSet<string> value))
			{
				value = (_simpleNames[text2] = new HashSet<string>());
			}
			value.Add(text);
			_usings.Add(text);
		}
		else if (_qualify.Contains(text2) && text.Length > 0)
		{
			text3 = text + ".";
		}
		if (text3.Length > 0)
		{
			_sb.Write(text3);
		}
		for (int i = 0; i < list.Count; i++)
		{
			if (i > 0)
			{
				_sb.Write(".");
			}
			_sb.Ref(list[i].Name, RefKind.Type, list[i].TypeDef);
			if (list[i].OwnCount <= 0)
			{
				continue;
			}
			_sb.Write("<");
			int num = ((args.Length != 0) ? list.Take(i).Sum((TypeTable.Level c) => c.OwnCount) : 0);
			for (int num2 = 0; num2 < list[i].OwnCount; num2++)
			{
				if (num2 > 0)
				{
					_sb.Write(", ");
				}
				if (args.Length != 0 && num + num2 < args.Length)
				{
					WriteType(args[num + num2]);
					continue;
				}
				int num3 = list[i].ParamStart + num2;
				_sb.Write((num3 >= 0 && num3 < _p.Meta.GenericParams.Length) ? _p.Meta.GetString(_p.Meta.GenericParams[num3].NameIndex) : "T");
			}
			_sb.Write(">");
		}
	}
}
