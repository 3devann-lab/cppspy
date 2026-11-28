using System;
using System.Collections.Generic;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class TypeTable
{
	public readonly record struct Level(int TypeDef, string Name, int ParamStart, int OwnCount);

	private readonly PtrReader _rd;

	private readonly Il2CppRegistration _reg;

	private readonly Il2CppMetadata _md;

	private readonly TypeRef?[] _cache;

	private readonly bool[] _busy;

	private int _stringDef = -2;

	private int _objectDef = -2;

	private static readonly TypeRef Unknown = new TypeRef
	{
		Code = 0
	};

	private int[]? _declaring;

	public int Count => _cache.Length;

	public int StringDef
	{
		get
		{
			if (_stringDef == -2)
			{
				return _stringDef = FindSystemType("String");
			}
			return _stringDef;
		}
	}

	public int ObjectDef
	{
		get
		{
			if (_objectDef == -2)
			{
				return _objectDef = FindSystemType("Object");
			}
			return _objectDef;
		}
	}

	public TypeTable(PtrReader rd, Il2CppRegistration reg, Il2CppMetadata md)
	{
		_rd = rd;
		_reg = reg;
		_md = md;
		_cache = new TypeRef[Math.Max(reg.TypesCount, 0L)];
		_busy = new bool[_cache.Length];
	}

	private int FindSystemType(string name)
	{
		for (int i = 0; i < _md.Types.Length; i++)
		{
			TypeDef typeDef = _md.Types[i];
			if (_md.GetString(typeDef.NameIndex) == name && _md.GetString(typeDef.NamespaceIndex) == "System")
			{
				return i;
			}
		}
		return -1;
	}

	public TypeRef Get(int typeIndex)
	{
		if (typeIndex < 0 || typeIndex >= _cache.Length)
		{
			return Unknown;
		}
		TypeRef typeRef = _cache[typeIndex];
		if (typeRef != null)
		{
			return typeRef;
		}
		lock (_cache)
		{
			return GetLocked(typeIndex);
		}
	}

	private TypeRef GetLocked(int typeIndex)
	{
		TypeRef typeRef = _cache[typeIndex];
		if (typeRef != null)
		{
			return typeRef;
		}
		if (_busy[typeIndex])
		{
			return Unknown;
		}
		_busy[typeIndex] = true;
		TypeRef typeRef2;
		try
		{
			ulong tp = _rd.Ptr(_reg.Types + (ulong)((long)typeIndex * 8L));
			typeRef2 = (_cache[typeIndex] = Decode(tp));
			typeRef2 = typeRef2;
		}
		catch (ArgumentOutOfRangeException)
		{
			typeRef2 = Unknown;
		}
		finally
		{
			_busy[typeIndex] = false;
		}
		return typeRef2;
	}

	public TypeRef Decode(ulong tp)
	{
		ulong num = _rd.Ptr(tp);
		uint num2 = _rd.U32(tp + 8);
		byte b = (byte)((num2 >> 16) & 0xFF);
		bool byRef = ((num2 >> 29) & 1) != 0;
		bool pinned = ((num2 >> 30) & 1) != 0;
		switch (b)
		{
		case 17:
		case 18:
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				TypeDef = (int)num
			};
		case 21:
		{
			ulong tp2 = _rd.Ptr(num);
			ulong num3 = _rd.Ptr(num + 8);
			TypeRef typeRef = Decode(tp2);
			uint num4 = _rd.U32(num3);
			ulong num5 = _rd.Ptr(num3 + 8);
			TypeRef[] array = new TypeRef[num4];
			for (uint num6 = 0u; num6 < num4; num6++)
			{
				array[num6] = Decode(_rd.Ptr(num5 + num6 * 8));
			}
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				TypeDef = typeRef.TypeDef,
				Args = array,
				GenericDefIsValueType = (typeRef.Code == 17)
			};
		}
		case 15:
		case 29:
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				Element = Decode(num)
			};
		case 20:
		{
			TypeRef element = Decode(_rd.Ptr(num));
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				Element = element,
				Rank = Math.Max(1, (int)_rd.U8(num + 8))
			};
		}
		case 19:
		case 30:
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				GenericParam = (int)num
			};
		case 14:
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				TypeDef = StringDef
			};
		case 28:
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned,
				TypeDef = ObjectDef
			};
		default:
			return new TypeRef
			{
				Code = b,
				ByRef = byRef,
				Pinned = pinned
			};
		}
	}

	private static string? Keyword(byte code)
	{
		return code switch
		{
			1 => "void", 
			2 => "bool", 
			3 => "char", 
			4 => "sbyte", 
			5 => "byte", 
			6 => "short", 
			7 => "ushort", 
			8 => "int", 
			9 => "uint", 
			10 => "long", 
			11 => "ulong", 
			12 => "float", 
			13 => "double", 
			14 => "string", 
			28 => "object", 
			24 => "IntPtr", 
			25 => "UIntPtr", 
			22 => "TypedReference", 
			_ => null, 
		};
	}

	public string Name(int typeIndex, bool full = false)
	{
		return Name(Get(typeIndex), full);
	}

	public string Name(TypeRef t, bool full = false)
	{
		string text = BareName(t, full);
		if (!t.ByRef)
		{
			return text;
		}
		return "ref " + text;
	}

	public string BareName(TypeRef t, bool full = false)
	{
		string text = Keyword(t.Code);
		if (text != null)
		{
			return text;
		}
		switch (t.Code)
		{
		case 17:
		case 18:
			if (t.TypeDef < 0 || t.TypeDef >= _md.Types.Length)
			{
				return "?";
			}
			return DefinitionName(t.TypeDef, full, withGenericParams: true);
		case 21:
			if (t.TypeDef < 0 || t.TypeDef >= _md.Types.Length)
			{
				return "?";
			}
			return InstanceName(t.TypeDef, t.Args, full);
		case 29:
			return BareName(t.Element, full) + "[]";
		case 20:
			return BareName(t.Element, full) + "[" + new string(',', t.Rank - 1) + "]";
		case 15:
			return BareName(t.Element, full) + "*";
		case 19:
		case 30:
			if (t.GenericParam < 0 || t.GenericParam >= _md.GenericParams.Length)
			{
				return "T";
			}
			return _md.GetString(_md.GenericParams[t.GenericParam].NameIndex);
		case 27:
			return "delegate*";
		default:
			return "?";
		}
	}

	public List<Level> Chain(int typeDef)
	{
		List<Level> list = new List<Level>();
		int num = typeDef;
		int num2 = 0;
		Stack<int> stack = new Stack<int>();
		while (num >= 0 && num2++ < 16)
		{
			stack.Push(num);
			num = Declaring(num);
		}
		int num3 = 0;
		while (stack.Count > 0)
		{
			int num4 = stack.Pop();
			TypeDef typeDef2 = _md.Types[num4];
			int num5 = 0;
			int num6 = 0;
			if (typeDef2.GenericContainerIndex >= 0 && typeDef2.GenericContainerIndex < _md.GenericContainers.Length)
			{
				GenericContainerDef genericContainerDef = _md.GenericContainers[typeDef2.GenericContainerIndex];
				num5 = genericContainerDef.TypeArgc;
				num6 = genericContainerDef.GenericParameterStart;
			}
			int num7 = Math.Max(0, num5 - num3);
			list.Add(new Level(num4, StripArity(_md.GetString(typeDef2.NameIndex)), num6 + (num5 - num7), num7));
			num3 = num5;
		}
		return list;
	}

	private string InstanceName(int typeDef, TypeRef[] args, bool full)
	{
		List<Level> list = Chain(typeDef);
		StringBuilder stringBuilder = new StringBuilder();
		if (full)
		{
			string text = _md.GetString(_md.Types[list[0].TypeDef].NamespaceIndex);
			if (text != null && text.Length > 0)
			{
				stringBuilder.Append(text).Append('.');
			}
		}
		int num = 0;
		for (int i = 0; i < list.Count; i++)
		{
			if (i > 0)
			{
				stringBuilder.Append('.');
			}
			stringBuilder.Append(list[i].Name);
			if (list[i].OwnCount <= 0)
			{
				continue;
			}
			stringBuilder.Append('<');
			for (int j = 0; j < list[i].OwnCount; j++)
			{
				if (j > 0)
				{
					stringBuilder.Append(", ");
				}
				stringBuilder.Append((num < args.Length) ? Name(args[num], full) : "?");
				num++;
			}
			stringBuilder.Append('>');
		}
		return stringBuilder.ToString();
	}

	public string DefinitionName(int typeDef, bool full, bool withGenericParams)
	{
		List<Level> list = Chain(typeDef);
		StringBuilder stringBuilder = new StringBuilder();
		if (full)
		{
			string text = _md.GetString(_md.Types[list[0].TypeDef].NamespaceIndex);
			if (text != null && text.Length > 0)
			{
				stringBuilder.Append(text).Append('.');
			}
		}
		for (int i = 0; i < list.Count; i++)
		{
			if (i > 0)
			{
				stringBuilder.Append('.');
			}
			stringBuilder.Append(list[i].Name);
			if (!withGenericParams || list[i].OwnCount <= 0)
			{
				continue;
			}
			stringBuilder.Append('<');
			for (int j = 0; j < list[i].OwnCount; j++)
			{
				if (j > 0)
				{
					stringBuilder.Append(", ");
				}
				int num = list[i].ParamStart + j;
				stringBuilder.Append((num >= 0 && num < _md.GenericParams.Length) ? _md.GetString(_md.GenericParams[num].NameIndex) : "T");
			}
			stringBuilder.Append('>');
		}
		return stringBuilder.ToString();
	}

	public int Declaring(int typeDef)
	{
		if (_declaring == null)
		{
			int[] array = new int[_md.Types.Length];
			Array.Fill(array, -1);
			for (int i = 0; i < _md.Types.Length; i++)
			{
				TypeDef typeDef2 = _md.Types[i];
				for (int j = 0; j < typeDef2.NestedTypeCount; j++)
				{
					int num = typeDef2.NestedTypesStart + j;
					if (num >= 0 && num < _md.NestedTypes.Length)
					{
						int num2 = _md.NestedTypes[num];
						if (num2 >= 0 && num2 < array.Length)
						{
							array[num2] = i;
						}
					}
				}
			}
			_declaring = array;
		}
		return _declaring[typeDef];
	}

	public static string StripArity(string name)
	{
		int num = name.IndexOf('`');
		if (num >= 0)
		{
			return name.Substring(0, num);
		}
		return name;
	}

	public static int Arity(string name)
	{
		int num = name.IndexOf('`');
		if (num < 0 || !int.TryParse(name.AsSpan(num + 1), out var result))
		{
			return 0;
		}
		return result;
	}
}
