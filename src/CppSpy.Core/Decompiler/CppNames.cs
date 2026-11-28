using System.Collections.Generic;
using System.Text;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public static class CppNames
{
	public static string Ident(string s)
	{
		if (s.Length == 0)
		{
			return "_";
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			stringBuilder.Append((char.IsLetterOrDigit(c) || c == '_') ? c : '_');
		}
		if (char.IsDigit(stringBuilder[0]))
		{
			stringBuilder.Insert(0, '_');
		}
		return stringBuilder.ToString();
	}

	public static string TypeBase(Il2CppProgram p, int typeDef)
	{
		List<TypeTable.Level> list = p.TypeTable.Chain(typeDef);
		StringBuilder stringBuilder = new StringBuilder();
		string text = p.Types[list[0].TypeDef].Namespace;
		if (text.Length > 0)
		{
			stringBuilder.Append(Ident(text)).Append('_');
		}
		for (int i = 0; i < list.Count; i++)
		{
			if (i > 0)
			{
				stringBuilder.Append('_');
			}
			stringBuilder.Append(Ident(list[i].Name));
			if (list[i].OwnCount > 0)
			{
				stringBuilder.Append('_').Append(list[i].OwnCount);
			}
		}
		return stringBuilder.ToString();
	}

	public static string TypeStruct(Il2CppProgram p, int typeDef)
	{
		return TypeBase(p, typeDef) + "_t";
	}

	public static string MethodName(Il2CppProgram p, MethodInfo m)
	{
		string value = TypeBase(p, m.TypeIndex);
		string value2 = ((m.Name == ".ctor") ? "_ctor" : ((m.Name == ".cctor") ? "_cctor" : Ident(m.Name)));
		return $"{value}_{value2}_m{m.Index}";
	}

	public static string FieldName(string name)
	{
		return "___" + Ident(name);
	}

	public static string? Primitive(byte code)
	{
		return code switch
		{
			1 => "void", 
			2 => "bool", 
			3 => "Il2CppChar", 
			4 => "int8_t", 
			5 => "uint8_t", 
			6 => "int16_t", 
			7 => "uint16_t", 
			8 => "int32_t", 
			9 => "uint32_t", 
			10 => "int64_t", 
			11 => "uint64_t", 
			12 => "float", 
			13 => "double", 
			24 => "intptr_t", 
			25 => "uintptr_t", 
			_ => null, 
		};
	}

	public static void WriteType(SourceBuilder sb, Il2CppProgram p, TypeRef t, bool pointerForClasses = true)
	{
		string text = Primitive(t.Code);
		if (text != null)
		{
			sb.Write(text);
			return;
		}
		int num;
		switch (t.Code)
		{
		case 14:
			sb.Write("String_t*");
			return;
		case 28:
			sb.Write("RuntimeObject*");
			return;
		case 20:
		case 29:
		{
			TypeRef element = t.Element;
			if (element != null)
			{
				WriteElementName(sb, p, element);
				sb.Write("U5BU5D_t*");
				return;
			}
			break;
		}
		case 15:
		{
			TypeRef element2 = t.Element;
			if (element2 != null)
			{
				WriteType(sb, p, element2);
				sb.Write("*");
				return;
			}
			break;
		}
		case 17:
			num = 2;
			goto IL_00c0;
		case 21:
			num = 3;
			goto IL_00c0;
		case 18:
			{
				if (t.TypeDef >= 0)
				{
					sb.Ref(TypeStruct(p, t.TypeDef), RefKind.Type, t.TypeDef);
					if (pointerForClasses)
					{
						sb.Write("*");
					}
					return;
				}
				break;
			}
			IL_00c0:
			if (!t.IsValueType || t.TypeDef < 0)
			{
				if (num == 2)
				{
					break;
				}
				if (num == 3)
				{
					goto case 18;
				}
			}
			if (p.Types[t.TypeDef].IsEnum)
			{
				sb.Write("int32_t");
			}
			else
			{
				sb.Ref(TypeStruct(p, t.TypeDef), RefKind.Type, t.TypeDef);
			}
			return;
		}
		sb.Write("void*");
	}

	private static void WriteElementName(SourceBuilder sb, Il2CppProgram p, TypeRef el)
	{
		string text = Primitive(el.Code);
		if (text != null)
		{
			sb.Write(text switch
			{
				"int32_t" => "Int32", 
				"float" => "Single", 
				"double" => "Double", 
				"bool" => "Boolean", 
				"uint8_t" => "Byte", 
				"int64_t" => "Int64", 
				"int16_t" => "Int16", 
				"Il2CppChar" => "Char", 
				_ => text, 
			});
		}
		else if (el.Code == 14)
		{
			sb.Write("String");
		}
		else if (el.Code == 28)
		{
			sb.Write("Object");
		}
		else if (el.TypeDef >= 0)
		{
			sb.Ref(TypeBase(p, el.TypeDef), RefKind.Type, el.TypeDef);
		}
		else
		{
			sb.Write("Object");
		}
	}
}
