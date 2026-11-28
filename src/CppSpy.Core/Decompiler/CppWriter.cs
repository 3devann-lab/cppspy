using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class CppWriter
{
	private readonly Il2CppProgram _p;

	private readonly MethodDecompiler _dec;

	private readonly Il2CppModel _m;

	private SourceBuilder _sb = new SourceBuilder();

	public CppWriter(Il2CppProgram program, MethodDecompiler decompiler)
	{
		_p = program;
		_dec = decompiler;
		_m = decompiler.Environment.Model;
	}

	public SourceDoc WriteType(int typeDef, bool includeBodies = true)
	{
		_sb = new SourceBuilder();
		TypeInfo typeInfo = _p.Types[typeDef];
		string value = ((typeInfo.ImageIndex >= 0) ? _p.Images[typeInfo.ImageIndex].Name : "");
		_sb.Line($"// {_p.TypeName(typeDef)}   ({value})");
		_sb.Line("// C++ in the style of Unity's IL2CPP output, rebuilt from the compiled code and the metadata.");
		_sb.Line();
		EmitType(typeDef, includeBodies);
		foreach (int item in typeInfo.Nested.OrderBy((int n) => n))
		{
			_sb.Line();
			EmitType(item, includeBodies);
		}
		return _sb.Build();
	}

	public SourceDoc WriteMethod(int methodIndex, bool includeBodies = true)
	{
		_sb = new SourceBuilder();
		MethodInfo methodInfo = _p.Methods[methodIndex];
		_sb.Line("// " + _p.TypeName(methodInfo.TypeIndex) + "::" + methodInfo.Name);
		EmitMethod(methodInfo, includeBodies);
		return _sb.Build();
	}

	private void EmitType(int typeDef, bool includeBodies = true)
	{
		TypeInfo typeInfo = _p.Types[typeDef];
		TypeLayout typeLayout = _m.Layout(typeDef);
		string text = CppNames.TypeStruct(_p, typeDef);
		_sb.AnchorType(typeDef);
		if (typeInfo.IsEnum)
		{
			EmitEnum(typeDef, text);
			return;
		}
		_sb.Write("struct ");
		_sb.Ref(text, RefKind.Type, typeDef);
		int num = _m.ParentOf(typeDef);
		if (num >= 0 && !typeInfo.IsValueType && !_m.IsSystemType(num, "Object"))
		{
			_sb.Write(" : ");
			_sb.Ref(CppNames.TypeStruct(_p, num), RefKind.Type, num);
		}
		else if (!typeInfo.IsValueType)
		{
			_sb.Write(" : Il2CppObject");
		}
		_sb.Line();
		_sb.Line("{");
		_sb.Indent();
		_sb.Line("public:");
		bool flag = false;
		TypeDef typeDef2 = _p.Meta.Types[typeDef];
		for (int i = 0; i < typeDef2.FieldCount; i++)
		{
			int num2 = typeDef2.FieldStart + i;
			if ((_p.FieldAttributes(num2) & 0x50) == 0)
			{
				FieldDef fieldDef = _p.Meta.Fields[num2];
				TypeRef t = _p.TypeTable.Get(fieldDef.TypeIndex);
				int num3 = _p.FieldOffset(typeDef, i);
				if (typeInfo.IsValueType && num3 >= 16)
				{
					num3 -= 16;
				}
				_sb.AnchorField(num2);
				CppNames.WriteType(_sb, _p, t);
				_sb.Write(" ");
				string text2 = _p.FieldDisplayName(num2);
				_sb.Ref(CppNames.FieldName(text2), RefKind.Field, num2);
				string text3 = _p.Meta.GetString(fieldDef.NameIndex);
				string text4 = ((text2 != text3) ? ("was " + text3 + ((num3 >= 0) ? $", 0x{num3:X}" : "")) : ((num3 >= 0) ? $"0x{num3:X}" : ""));
				_sb.Line((text4.Length > 0) ? (";   // " + text4) : ";");
				flag = true;
			}
		}
		if (!flag)
		{
			_sb.Line("// (no instance fields)");
		}
		_sb.Unindent();
		_sb.Line("};");
		List<FieldSlot> statics = typeLayout.Statics;
		if (statics.Count > 0)
		{
			_sb.Line();
			_sb.Write("struct ");
			_sb.Ref(CppNames.TypeBase(_p, typeDef) + "_StaticFields", RefKind.Type, typeDef);
			_sb.Line();
			_sb.Line("{");
			_sb.Indent();
			foreach (FieldSlot item in statics.OrderBy((FieldSlot s) => s.Offset))
			{
				_sb.AnchorField(item.FieldIndex);
				_sb.Write("");
				CppNames.WriteType(_sb, _p, item.Type);
				_sb.Write(" ");
				string text5 = _p.FieldDisplayName(item.FieldIndex);
				_sb.Ref(CppNames.FieldName(text5), RefKind.Field, item.FieldIndex);
				string text6 = ((text5 != item.Name) ? $"was {item.Name}, offset 0x{item.Offset:X}" : $"offset 0x{item.Offset:X}");
				_sb.Line(";   // " + text6);
			}
			_sb.Unindent();
			_sb.Line("};");
		}
		foreach (int item2 in _p.TypeMethods(typeDef))
		{
			MethodInfo m = _p.Methods[item2];
			_sb.Line();
			EmitMethod(m, includeBodies);
		}
	}

	private void EmitEnum(int typeDef, string name)
	{
		_sb.Write("enum ");
		_sb.Ref(name, RefKind.Type, typeDef);
		_sb.Line();
		_sb.Line("{");
		_sb.Indent();
		_ = _dec.Environment.Model;
		TypeDef typeDef2 = _p.Meta.Types[typeDef];
		Constants constants = new Constants(_p);
		TypeRef type = new TypeRef
		{
			Code = constants.UnderlyingCode(typeDef)
		};
		for (int i = 0; i < typeDef2.FieldCount; i++)
		{
			int num = typeDef2.FieldStart + i;
			if ((_p.FieldAttributes(num) & 0x40) == 0)
			{
				continue;
			}
			_sb.AnchorField(num);
			string s = _p.FieldDisplayName(num);
			object obj2;
			if (constants.TryFieldDefault(num, out var def))
			{
				object obj = constants.Read(type, def.DataIndex);
				if (obj != null)
				{
					obj2 = Convert.ToString(obj, CultureInfo.InvariantCulture);
					goto IL_010a;
				}
			}
			obj2 = "0";
			goto IL_010a;
			IL_010a:
			string text = (string)obj2;
			_sb.Ref(CppNames.TypeBase(_p, typeDef) + "_" + CppNames.Ident(s), RefKind.Field, num);
			_sb.Line(" = " + text + ",");
		}
		_sb.Unindent();
		_sb.Line("};");
	}

	private void EmitMethod(MethodInfo m, bool includeBodies = true)
	{
		MethodSig methodSig = _m.Sig(m.Index);
		_sb.AnchorMethod(m.Index);
		if (m.Address != 0L)
		{
			_sb.Line($"// RVA: 0x{m.Address - _p.Image.BaseAddr:X}  VA: 0x{m.Address:X}");
		}
		else
		{
			_sb.Line("// RVA: -1 (no native code)");
		}
		if (m.Name == ".cctor" || methodSig.Return.Code == 1)
		{
			_sb.Write("void");
		}
		else
		{
			CppNames.WriteType(_sb, _p, methodSig.Return);
		}
		_sb.Write(" ");
		_sb.Ref(CppNames.MethodName(_p, m), RefKind.Method, m.Index);
		_sb.Write("(");
		bool first = true;
		if (!methodSig.IsStatic)
		{
			Sep();
			CppNames.WriteType(_sb, _p, new TypeRef
			{
				Code = (byte)(_p.Types[methodSig.DeclaringType].IsValueType ? 17 : 18),
				TypeDef = methodSig.DeclaringType
			});
			if (_p.Types[methodSig.DeclaringType].IsValueType)
			{
				_sb.Write("*");
			}
			_sb.Write(" __this");
		}
		ParamSig[] array = methodSig.Params;
		foreach (ParamSig paramSig in array)
		{
			Sep();
			CppNames.WriteType(_sb, _p, paramSig.Type);
			if (paramSig.ByRef && !paramSig.Type.ByRef)
			{
				_sb.Write("*");
			}
			else if (paramSig.ByRef)
			{
				_sb.Write("*");
			}
			_sb.Write(" " + Il2CppLowering.Sanitize(paramSig.Name));
		}
		Sep();
		_sb.Write("const RuntimeMethod* method");
		_sb.Write(")");
		if (m.IsAbstract || m.Address == 0L || (_p.Types[m.TypeIndex].IsInterface && !m.IsStatic))
		{
			_sb.Line(";");
			return;
		}
		_sb.Line();
		if (!includeBodies || !_dec.WriteBodyCpp(m, _sb))
		{
			_sb.Line("{ }");
		}
		void Sep()
		{
			if (!first)
			{
				_sb.Write(", ");
			}
			first = false;
		}
	}
}
