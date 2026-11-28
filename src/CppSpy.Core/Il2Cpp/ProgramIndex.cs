using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class ProgramIndex
{
	private readonly Il2CppProgram _p;

	private string[]? _typeFull;

	private int[]? _fieldOwner;

	private HashSet<int>? _accessors;

	private readonly ConcurrentDictionary<int, TypeKind> _kinds = new ConcurrentDictionary<int, TypeKind>();

	public ProgramIndex(Il2CppProgram p)
	{
		_p = p;
	}

	public TypeKind KindOf(int typeDef)
	{
		if (_kinds.TryGetValue(typeDef, out var value))
		{
			return value;
		}
		TypeInfo typeInfo = _p.Types[typeDef];
		value = (typeInfo.IsInterface ? TypeKind.Interface : (typeInfo.IsEnum ? TypeKind.Enum : (typeInfo.IsValueType ? TypeKind.Struct : ((typeInfo.Def.ParentIndex >= 0 && IsSystem(_p.TypeTable.Get(typeInfo.Def.ParentIndex), "MulticastDelegate")) ? TypeKind.Delegate : ((typeInfo.IsAbstract && typeInfo.IsSealed) ? TypeKind.StaticClass : TypeKind.Class)))));
		return _kinds[typeDef] = value;
	}

	private bool IsSystem(TypeRef t, string name)
	{
		if (t.TypeDef >= 0 && t.TypeDef < _p.Types.Length && _p.Types[t.TypeDef].Namespace == "System")
		{
			return _p.Types[t.TypeDef].Name == name;
		}
		return false;
	}

	public string TypeFullName(int typeDef)
	{
		if (_typeFull == null)
		{
			_typeFull = new string[_p.Types.Length];
		}
		ref string reference = ref _typeFull[typeDef];
		return reference ?? (reference = _p.TypeName(typeDef));
	}

	public int FieldOwner(int fieldIndex)
	{
		if (_fieldOwner == null)
		{
			int[] array = new int[_p.Meta.Fields.Length];
			Array.Fill(array, -1);
			for (int i = 0; i < _p.Meta.Types.Length; i++)
			{
				TypeDef typeDef = _p.Meta.Types[i];
				for (int j = 0; j < typeDef.FieldCount; j++)
				{
					int num = typeDef.FieldStart + j;
					if (num >= 0 && num < array.Length)
					{
						array[num] = i;
					}
				}
			}
			_fieldOwner = array;
		}
		if (fieldIndex < 0 || fieldIndex >= _fieldOwner.Length)
		{
			return -1;
		}
		return _fieldOwner[fieldIndex];
	}

	public bool IsAccessor(int methodIndex)
	{
		if (_accessors == null)
		{
			HashSet<int> hashSet = new HashSet<int>();
			Il2CppMetadata meta = _p.Meta;
			for (int i = 0; i < meta.Types.Length; i++)
			{
				TypeDef typeDef = meta.Types[i];
				for (int j = 0; j < typeDef.PropertyCount; j++)
				{
					int num = typeDef.PropertyStart + j;
					if (num >= 0 && num < meta.Properties.Length)
					{
						PropertyDef propertyDef = meta.Properties[num];
						if (propertyDef.Get >= 0)
						{
							hashSet.Add(typeDef.MethodStart + propertyDef.Get);
						}
						if (propertyDef.Set >= 0)
						{
							hashSet.Add(typeDef.MethodStart + propertyDef.Set);
						}
					}
				}
				for (int k = 0; k < typeDef.EventCount; k++)
				{
					int num2 = typeDef.EventStart + k;
					if (num2 >= 0 && num2 < meta.Events.Length)
					{
						EventDef eventDef = meta.Events[num2];
						if (eventDef.Add >= 0)
						{
							hashSet.Add(typeDef.MethodStart + eventDef.Add);
						}
						if (eventDef.Remove >= 0)
						{
							hashSet.Add(typeDef.MethodStart + eventDef.Remove);
						}
						if (eventDef.Raise >= 0)
						{
							hashSet.Add(typeDef.MethodStart + eventDef.Raise);
						}
					}
				}
			}
			_accessors = hashSet;
		}
		return _accessors.Contains(methodIndex);
	}

	public string MethodSignature(MethodInfo m, bool withReturn = true)
	{
		StringBuilder stringBuilder = new StringBuilder();
		MethodDef def = m.Def;
		string name = m.Name;
		bool flag = ((name == ".ctor" || name == ".cctor") ? true : false);
		bool flag2 = flag;
		if (withReturn && !flag2)
		{
			stringBuilder.Append(_p.TypeTable.Name(def.ReturnType)).Append(' ');
		}
		stringBuilder.Append(flag2 ? _p.Types[m.TypeIndex].Name : m.Name);
		IReadOnlyList<string> readOnlyList = _p.MethodGenericParams(m);
		if (readOnlyList.Count > 0)
		{
			stringBuilder.Append('<').Append(string.Join(", ", readOnlyList)).Append('>');
		}
		stringBuilder.Append('(');
		for (int i = 0; i < def.ParameterCount; i++)
		{
			int num = def.ParameterStart + i;
			if (num < 0 || num >= _p.Meta.Parameters.Length)
			{
				break;
			}
			if (i > 0)
			{
				stringBuilder.Append(", ");
			}
			ParamDef paramDef = _p.Meta.Parameters[num];
			TypeRef typeRef = _p.TypeTable.Get(paramDef.TypeIndex);
			ushort num2 = _p.ParamAttrs(num);
			if (typeRef.ByRef)
			{
				stringBuilder.Append(((num2 & 2) != 0 && (num2 & 1) == 0) ? "out " : "ref ");
			}
			stringBuilder.Append(_p.TypeTable.BareName(typeRef)).Append(' ').Append(_p.Meta.GetString(paramDef.NameIndex));
		}
		return stringBuilder.Append(')').ToString();
	}

	public static string Access(ushort flags)
	{
		return (flags & 7) switch
		{
			1 => "private", 
			2 => "private protected", 
			3 => "internal", 
			4 => "protected", 
			5 => "protected internal", 
			6 => "public", 
			_ => "", 
		};
	}
}
