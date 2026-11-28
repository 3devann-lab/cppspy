using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class Il2CppModel
{
	public enum PassKind
	{
		Int,
		Float,
		Double,
		Hfa,
		SmallStruct,
		LargeStruct,
		Void
	}

	private readonly ConcurrentDictionary<int, TypeLayout> _layouts = new ConcurrentDictionary<int, TypeLayout>();

	private readonly ConcurrentDictionary<int, MethodSig> _sigs = new ConcurrentDictionary<int, MethodSig>();

	private readonly ConcurrentDictionary<int, int[]> _ancestors = new ConcurrentDictionary<int, int[]>();

	private CsType? _stringCs;

	private readonly ConcurrentDictionary<TypeRef, TypeLayout> _byRef = new ConcurrentDictionary<TypeRef, TypeLayout>(ReferenceEqualityComparer.Instance);

	private readonly ConcurrentDictionary<string, TypeLayout> _instLayouts = new ConcurrentDictionary<string, TypeLayout>();

	[ThreadStatic]
	private static HashSet<string>? _genericBusy;

	private readonly ConcurrentDictionary<int, MethodSig> _instSigs = new ConcurrentDictionary<int, MethodSig>();

	public Il2CppProgram P { get; }

	public CsType StringCs => _stringCs ?? (_stringCs = ToCs(new TypeRef
	{
		Code = 14,
		TypeDef = P.TypeTable.StringDef
	}));

	public Il2CppModel(Il2CppProgram program)
	{
		P = program;
	}

	public int ParentOf(int typeDef)
	{
		if (typeDef < 0 || typeDef >= P.Types.Length)
		{
			return -1;
		}
		int parentIndex = P.Types[typeDef].Def.ParentIndex;
		if (parentIndex < 0)
		{
			return -1;
		}
		return P.TypeTable.Get(parentIndex).TypeDef;
	}

	public int[] Ancestors(int typeDef)
	{
		return _ancestors.GetOrAdd(typeDef, delegate(int td)
		{
			List<int> list = new List<int>();
			int num = td;
			int num2 = 0;
			while (num >= 0 && num2 < 64)
			{
				list.Add(num);
				num = ParentOf(num);
				num2++;
			}
			return list.ToArray();
		});
	}

	public bool IsSubclassOf(int typeDef, int baseDef)
	{
		if (typeDef >= 0)
		{
			return Ancestors(typeDef).Contains(baseDef);
		}
		return false;
	}

	public string FullName(int typeDef)
	{
		return P.Index.TypeFullName(typeDef);
	}

	public bool IsSystemType(int typeDef, string name)
	{
		if (typeDef >= 0 && typeDef < P.Types.Length && P.Types[typeDef].Namespace == "System")
		{
			return P.Types[typeDef].Name == name;
		}
		return false;
	}

	public int SizeOf(TypeRef t, out int align, out bool known)
	{
		known = true;
		align = 1;
		if (t.ByRef)
		{
			align = 8;
			return 8;
		}
		switch (t.Code)
		{
		case 1:
			return 0;
		case 2:
		case 4:
		case 5:
			return 1;
		case 3:
		case 6:
		case 7:
			align = 2;
			return 2;
		case 8:
		case 9:
		case 12:
			align = 4;
			return 4;
		case 10:
		case 11:
		case 13:
		case 24:
		case 25:
			align = 8;
			return 8;
		case 17:
		case 21:
			if (t.IsValueType && t.TypeDef >= 0)
			{
				TypeLayout typeLayout = Layout(t);
				align = typeLayout.Align;
				known = typeLayout.SizeKnown && !HasOpenArgs(t);
				return typeLayout.Size;
			}
			break;
		}
		align = 8;
		return 8;
	}

	public bool IsGenericDef(int typeDef)
	{
		if (typeDef >= 0 && typeDef < P.Meta.Types.Length)
		{
			return P.Meta.Types[typeDef].GenericContainerIndex >= 0;
		}
		return false;
	}

	public static bool IsOpen(TypeRef t)
	{
		return HasOpenArgs(t);
	}

	private static bool HasOpenArgs(TypeRef t)
	{
		byte code = t.Code;
		if ((code == 19 || code == 30) ? true : false)
		{
			return true;
		}
		TypeRef[] args = t.Args;
		for (int i = 0; i < args.Length; i++)
		{
			if (HasOpenArgs(args[i]))
			{
				return true;
			}
		}
		TypeRef element = t.Element;
		if (element != null)
		{
			return HasOpenArgs(element);
		}
		return false;
	}

	public TypeLayout Layout(TypeRef t)
	{
		if (t.TypeDef < 0)
		{
			return Layout(0);
		}
		if (!IsGenericDef(t.TypeDef))
		{
			return Layout(t.TypeDef);
		}
		if (_byRef.TryGetValue(t, out TypeLayout value))
		{
			return value;
		}
		string key = t.TypeDef + "<" + string.Join(",", t.Args.Select((TypeRef a) => P.TypeTable.Name(a))) + ">";
		TypeLayout orAdd = _instLayouts.GetOrAdd(key, (string _) => BuildGenericLayout(t.TypeDef, t.Args, key));
		_byRef.TryAdd(t, orAdd);
		return orAdd;
	}

	private static int AlignUp(int value, int align)
	{
		if (align > 1)
		{
			return (value + align - 1) / align * align;
		}
		return value;
	}

	private TypeLayout BuildGenericLayout(int typeDef, TypeRef[] args, string key)
	{
		TypeInfo typeInfo = P.Types[typeDef];
		TypeLayout typeLayout = new TypeLayout
		{
			TypeDef = typeDef,
			IsValueType = typeInfo.IsValueType,
			IsEnum = typeInfo.IsEnum
		};
		HashSet<string> hashSet = _genericBusy ?? (_genericBusy = new HashSet<string>());
		if (!hashSet.Add(key))
		{
			typeLayout.SizeKnown = false;
			typeLayout.Size = 8;
			typeLayout.Align = 8;
			return typeLayout;
		}
		try
		{
			int num = 0;
			int num2 = 1;
			if (!typeInfo.IsValueType)
			{
				num2 = 8;
				num = 16;
				if (typeInfo.Def.ParentIndex >= 0)
				{
					TypeRef typeRef = P.TypeTable.Get(typeInfo.Def.ParentIndex);
					if (typeRef.TypeDef >= 0 && typeRef.TypeDef != typeDef)
					{
						TypeLayout typeLayout2 = Layout(Subst(typeRef, args, Array.Empty<TypeRef>()));
						typeLayout.Instance.AddRange(typeLayout2.Instance);
						num = AlignUp(typeLayout2.Size, 8);
						if (!typeLayout2.SizeKnown)
						{
							typeLayout.SizeKnown = false;
						}
					}
				}
			}
			int value = 0;
			TypeDef typeDef2 = P.Meta.Types[typeDef];
			for (int i = 0; i < typeDef2.FieldCount; i++)
			{
				int num3 = typeDef2.FieldStart + i;
				if (num3 < 0 || num3 >= P.Meta.Fields.Length)
				{
					break;
				}
				FieldDef fieldDef = P.Meta.Fields[num3];
				ushort num4 = P.FieldAttributes(num3);
				if ((num4 & 0x40) == 0)
				{
					bool flag = (num4 & 0x10) != 0;
					TypeRef typeRef2 = Subst(P.TypeTable.Get(fieldDef.TypeIndex), args, Array.Empty<TypeRef>());
					int align;
					bool known;
					int num5 = SizeOf(typeRef2, out align, out known);
					if (!known)
					{
						typeLayout.SizeKnown = false;
					}
					int num6;
					if (flag)
					{
						num6 = AlignUp(value, align);
						value = num6 + num5;
					}
					else
					{
						num6 = AlignUp(num, align);
						num = num6 + num5;
						num2 = Math.Max(num2, align);
					}
					FieldSlot item = new FieldSlot
					{
						FieldIndex = num3,
						Owner = typeDef,
						Name = P.Meta.GetString(fieldDef.NameIndex),
						Type = typeRef2,
						Offset = num6,
						Size = num5,
						IsStatic = flag,
						IsFloat = (uint)(typeRef2.Code - 12) <= 1u
					};
					(flag ? typeLayout.Statics : typeLayout.Instance).Add(item);
				}
			}
			typeLayout.Instance.Sort((FieldSlot a, FieldSlot b) => a.Offset.CompareTo(b.Offset));
			typeLayout.Align = num2;
			typeLayout.Size = ((!typeInfo.IsValueType) ? Math.Max(num, 16) : ((typeLayout.Instance.Count == 0) ? 1 : AlignUp(num, num2)));
			if (args.Length == 0 || HasOpenArgs(new TypeRef
			{
				Code = 21,
				TypeDef = typeDef,
				Args = args
			}))
			{
				typeLayout.SizeKnown = false;
			}
			return typeLayout;
		}
		finally
		{
			hashSet.Remove(key);
		}
	}

	public TypeLayout Layout(int typeDef)
	{
		if (_layouts.TryGetValue(typeDef, out TypeLayout value))
		{
			return value;
		}
		TypeLayout value2 = (IsGenericDef(typeDef) ? BuildGenericLayout(typeDef, Array.Empty<TypeRef>(), typeDef + "<>") : BuildLayout(typeDef, new HashSet<int>()));
		TypeLayout orAdd = _layouts.GetOrAdd(typeDef, value2);
		FinishStatics(orAdd);
		return orAdd;
	}

	private void FinishStatics(TypeLayout layout)
	{
		foreach (FieldSlot @static in layout.Statics)
		{
			if (@static.Size < 0)
			{
				@static.Size = SizeOf(@static.Type, out var _, out var _);
			}
		}
	}

	private TypeLayout BuildLayout(int typeDef, HashSet<int> busy)
	{
		TypeInfo typeInfo = P.Types[typeDef];
		TypeLayout typeLayout = new TypeLayout
		{
			TypeDef = typeDef,
			IsValueType = typeInfo.IsValueType,
			IsEnum = typeInfo.IsEnum
		};
		if (!busy.Add(typeDef))
		{
			typeLayout.SizeKnown = false;
			typeLayout.Size = 8;
			typeLayout.Align = 8;
			return typeLayout;
		}
		int num = ParentOf(typeDef);
		if (num >= 0 && !typeInfo.IsValueType)
		{
			TypeLayout typeLayout2 = Layout(num);
			typeLayout.Instance.AddRange(typeLayout2.Instance);
			typeLayout.Statics.AddRange(typeLayout2.Statics.Where((FieldSlot _) => false));
		}
		int num2 = 0;
		int num3 = 1;
		TypeDef typeDef2 = P.Meta.Types[typeDef];
		for (int num4 = 0; num4 < typeDef2.FieldCount; num4++)
		{
			int num5 = typeDef2.FieldStart + num4;
			if (num5 < 0 || num5 >= P.Meta.Fields.Length)
			{
				break;
			}
			FieldDef fieldDef = P.Meta.Fields[num5];
			TypeRef typeRef = P.TypeTable.Get(fieldDef.TypeIndex);
			ushort num6 = P.FieldAttributes(num5);
			bool flag = (num6 & 0x10) != 0;
			if ((num6 & 0x40) != 0)
			{
				continue;
			}
			int num7 = P.FieldOffset(typeDef, num4);
			if (typeInfo.IsValueType && !flag && num7 >= 16)
			{
				num7 -= 16;
			}
			int align = 1;
			bool known = true;
			int num8 = -1;
			if (!flag)
			{
				num8 = SizeOfNested(typeRef, busy, out align, out known);
			}
			if (!known)
			{
				typeLayout.SizeKnown = false;
			}
			FieldSlot item = new FieldSlot
			{
				FieldIndex = num5,
				Owner = typeDef,
				Name = P.Meta.GetString(fieldDef.NameIndex),
				Type = typeRef,
				Offset = num7,
				Size = num8,
				IsStatic = flag,
				IsFloat = (uint)(typeRef.Code - 12) <= 1u
			};
			if (flag)
			{
				typeLayout.Statics.Add(item);
				continue;
			}
			typeLayout.Instance.Add(item);
			if (num7 >= 0)
			{
				num2 = Math.Max(num2, num7 + num8);
				num3 = Math.Max(num3, align);
			}
		}
		typeLayout.Instance.Sort((FieldSlot a, FieldSlot b) => a.Offset.CompareTo(b.Offset));
		if (typeInfo.IsValueType)
		{
			typeLayout.Align = num3;
			typeLayout.Size = ((typeLayout.Instance.Count == 0) ? 1 : ((num2 + num3 - 1) / num3 * num3));
			ClassifyHfa(typeLayout);
		}
		else
		{
			typeLayout.Align = 8;
			typeLayout.Size = Math.Max(num2, 16);
		}
		busy.Remove(typeDef);
		return typeLayout;
	}

	private int SizeOfNested(TypeRef t, HashSet<int> busy, out int align, out bool known)
	{
		known = true;
		align = 1;
		if (t.ByRef)
		{
			align = 8;
			return 8;
		}
		if ((t.Code == 17 || t.Code == 21) && t.IsValueType && t.TypeDef >= 0)
		{
			if (IsGenericDef(t.TypeDef))
			{
				TypeLayout typeLayout = Layout(t);
				align = typeLayout.Align;
				known = typeLayout.SizeKnown && !HasOpenArgs(t);
				return typeLayout.Size;
			}
			if (_layouts.TryGetValue(t.TypeDef, out TypeLayout value))
			{
				align = value.Align;
				known = value.SizeKnown && t.Args.Length == 0;
				return value.Size;
			}
			if (busy.Contains(t.TypeDef))
			{
				known = false;
				align = 8;
				return 8;
			}
			TypeLayout typeLayout2 = BuildLayout(t.TypeDef, busy);
			if (_layouts.TryAdd(t.TypeDef, typeLayout2))
			{
				FinishStatics(typeLayout2);
			}
			else
			{
				typeLayout2 = _layouts[t.TypeDef];
			}
			align = typeLayout2.Align;
			known = typeLayout2.SizeKnown && t.Args.Length == 0;
			return typeLayout2.Size;
		}
		return SizeOf(t, out align, out known);
	}

	private void ClassifyHfa(TypeLayout lay)
	{
		List<(int, bool)> list = new List<(int, bool)>();
		bool flag = !Flatten(lay.TypeDef, 0, list, 0);
		if (!flag)
		{
			int count = list.Count;
			bool flag2 = ((count < 1 || count > 4) ? true : false);
			flag = flag2;
		}
		if (!flag)
		{
			bool dbl = list[0].Item2;
			if (!list.Any<(int, bool)>(((int Offset, bool Dbl) f) => f.Dbl != dbl))
			{
				lay.HfaCount = list.Count;
				lay.HfaDouble = dbl;
			}
		}
	}

	private bool Flatten(int typeDef, int baseOffset, List<(int, bool)> flat, int depth)
	{
		if (depth > 4)
		{
			return false;
		}
		_layouts.TryGetValue(typeDef, out TypeLayout _);
		TypeDef typeDef2 = P.Meta.Types[typeDef];
		for (int i = 0; i < typeDef2.FieldCount; i++)
		{
			int num = typeDef2.FieldStart + i;
			if ((P.FieldAttributes(num) & 0x50) != 0)
			{
				continue;
			}
			TypeRef typeRef = P.TypeTable.Get(P.Meta.Fields[num].TypeIndex);
			int num2 = baseOffset + Math.Max(P.FieldOffset(typeDef, i), 0);
			switch (typeRef.Code)
			{
			case 12:
				flat.Add((num2, false));
				continue;
			case 13:
				flat.Add((num2, true));
				continue;
			case 17:
				if (typeRef.TypeDef >= 0 && !P.Types[typeRef.TypeDef].IsEnum)
				{
					if (Flatten(typeRef.TypeDef, num2, flat, depth + 1))
					{
						continue;
					}
					return false;
				}
				break;
			}
			return false;
		}
		return true;
	}

	public CsType ToCs(TypeRef t)
	{
		if (t.ByRef)
		{
			return new CsType(CsKind.Pointer, "ref", 64, Signed: false, t);
		}
		int num;
		switch (t.Code)
		{
		case 1:
			return CsType.Void;
		case 2:
			return CsType.Bool;
		case 4:
			return CsType.Int8;
		case 5:
			return CsType.UInt8;
		case 6:
			return CsType.Int16;
		case 7:
			return CsType.UInt16;
		case 3:
			return CsType.Char;
		case 8:
			return CsType.Int32;
		case 9:
			return CsType.UInt32;
		case 10:
			return CsType.Int64;
		case 11:
			return CsType.UInt64;
		case 12:
			return CsType.Single;
		case 13:
			return CsType.Double;
		case 24:
			return CsType.IntPtr;
		case 25:
			return new CsType(CsKind.Int, "UIntPtr", 64, Signed: false);
		case 14:
			return new CsType(CsKind.Ref, "string", 64, Signed: false, t);
		case 28:
			return new CsType(CsKind.Ref, "object", 64, Signed: false, t);
		case 17:
			num = 0;
			goto IL_017f;
		case 21:
			num = 1;
			goto IL_017f;
		case 18:
		case 20:
		case 29:
			return new CsType(CsKind.Ref, P.TypeTable.BareName(t), 64, Signed: false, t);
		case 15:
		case 27:
			{
				return new CsType(CsKind.Pointer, "void*", 64, Signed: false, t);
			}
			IL_017f:
			if (!t.IsValueType)
			{
				if (num == 0)
				{
					break;
				}
				if (num == 1)
				{
					goto case 18;
				}
			}
			return P.Types[Math.Max(t.TypeDef, 0)].IsEnum ? new CsType(CsKind.Int, P.TypeTable.BareName(t), EnumBits(t.TypeDef), EnumSigned(t.TypeDef), t) : new CsType(CsKind.Struct, P.TypeTable.BareName(t), Layout(t.TypeDef).Size * 8, Signed: true, t);
		}
		return CsType.Unknown;
	}

	private int EnumBits(int typeDef)
	{
		FieldSlot? fieldSlot = Layout(typeDef).Instance.FirstOrDefault((FieldSlot f) => !f.IsStatic);
		if (fieldSlot == null)
		{
			return 32;
		}
		return fieldSlot.Size * 8;
	}

	private bool EnumSigned(int typeDef)
	{
		switch (Layout(typeDef).Instance.FirstOrDefault()?.Type.Code ?? 8)
		{
		case 4:
		case 6:
		case 8:
		case 10:
			return true;
		default:
			return false;
		}
	}

	public CsType ClassType(int typeDef)
	{
		TypeInfo typeInfo = P.Types[typeDef];
		TypeRef t = new TypeRef
		{
			Code = (byte)(typeInfo.IsValueType ? 17 : 18),
			TypeDef = typeDef
		};
		return ToCs(t);
	}

	public MethodSig Sig(int methodIndex)
	{
		return _sigs.GetOrAdd(methodIndex, delegate(int mi)
		{
			MethodInfo methodInfo = P.Methods[mi];
			MethodDef def = methodInfo.Def;
			List<ParamSig> list = new List<ParamSig>();
			for (int i = 0; i < def.ParameterCount; i++)
			{
				int num = def.ParameterStart + i;
				if (num < 0 || num >= P.Meta.Parameters.Length)
				{
					break;
				}
				ParamDef paramDef = P.Meta.Parameters[num];
				TypeRef typeRef = P.TypeTable.Get(paramDef.TypeIndex);
				ushort num2 = P.ParamAttrs(num);
				list.Add(new ParamSig(P.Meta.GetString(paramDef.NameIndex), typeRef, typeRef.ByRef, (num2 & 2) != 0 && (num2 & 1) == 0));
			}
			return new MethodSig
			{
				MethodIndex = mi,
				Name = methodInfo.Name,
				DeclaringType = methodInfo.TypeIndex,
				IsStatic = methodInfo.IsStatic,
				Return = P.TypeTable.Get(def.ReturnType),
				Params = list.ToArray()
			};
		});
	}

	public TypeRef Subst(TypeRef t, TypeRef[] classArgs, TypeRef[] methodArgs)
	{
		if (classArgs.Length == 0 && methodArgs.Length == 0)
		{
			return t;
		}
		switch (t.Code)
		{
		case 19:
		case 30:
		{
			if (t.GenericParam < 0 || t.GenericParam >= P.Meta.GenericParams.Length)
			{
				return t;
			}
			int num = P.Meta.GenericParams[t.GenericParam].Num;
			TypeRef[] array = ((t.Code == 19) ? classArgs : methodArgs);
			if (num >= array.Length)
			{
				return t;
			}
			TypeRef typeRef = array[num];
			if (!t.ByRef || typeRef.ByRef)
			{
				return typeRef;
			}
			return new TypeRef
			{
				Code = typeRef.Code,
				ByRef = true,
				TypeDef = typeRef.TypeDef,
				Element = typeRef.Element,
				Args = typeRef.Args,
				Rank = typeRef.Rank,
				GenericParam = typeRef.GenericParam,
				GenericDefIsValueType = typeRef.GenericDefIsValueType
			};
		}
		case 15:
		case 20:
		case 29:
			if (t.Element != null)
			{
				return new TypeRef
				{
					Code = t.Code,
					ByRef = t.ByRef,
					Pinned = t.Pinned,
					Element = Subst(t.Element, classArgs, methodArgs),
					Rank = t.Rank
				};
			}
			break;
		case 21:
			return new TypeRef
			{
				Code = t.Code,
				ByRef = t.ByRef,
				Pinned = t.Pinned,
				TypeDef = t.TypeDef,
				Args = t.Args.Select((TypeRef a) => Subst(a, classArgs, methodArgs)).ToArray(),
				GenericDefIsValueType = t.GenericDefIsValueType
			};
		}
		return t;
	}

	public MethodSig SigInstantiated(int methodIndex, TypeRef[] classArgs, TypeRef[]? methodArgs = null)
	{
		MethodSig methodSig = Sig(methodIndex);
		if (methodArgs == null)
		{
			methodArgs = Array.Empty<TypeRef>();
		}
		if (classArgs.Length == 0 && methodArgs.Length == 0)
		{
			return methodSig;
		}
		return new MethodSig
		{
			MethodIndex = methodSig.MethodIndex,
			Name = methodSig.Name,
			DeclaringType = methodSig.DeclaringType,
			IsStatic = methodSig.IsStatic,
			Return = Subst(methodSig.Return, classArgs, methodArgs),
			Params = methodSig.Params.Select((ParamSig p) => p with
			{
				Type = Subst(p.Type, classArgs, methodArgs)
			}).ToArray()
		};
	}

	public MethodSig Sig(int methodIndex, GenericMethodInfo? generic)
	{
		MethodSig def = Sig(methodIndex);
		if (generic == null || (generic.ClassArgs.Length == 0 && generic.MethodArgs.Length == 0))
		{
			return def;
		}
		return _instSigs.GetOrAdd(generic.SpecIndex, (int _) => new MethodSig
		{
			MethodIndex = def.MethodIndex,
			Name = def.Name,
			DeclaringType = def.DeclaringType,
			IsStatic = def.IsStatic,
			Return = Subst(def.Return, generic.ClassArgs, generic.MethodArgs),
			Params = def.Params.Select((ParamSig p) => p with
			{
				Type = Subst(p.Type, generic.ClassArgs, generic.MethodArgs)
			}).ToArray()
		});
	}

	public PassKind Classify(TypeRef t, out int size, out TypeLayout? layout)
	{
		layout = null;
		size = 8;
		if (t.ByRef)
		{
			return PassKind.Int;
		}
		if (t.Code == 1)
		{
			size = 0;
			return PassKind.Void;
		}
		if (t.Code == 12)
		{
			size = 4;
			return PassKind.Float;
		}
		if (t.Code == 13)
		{
			return PassKind.Double;
		}
		if ((t.Code == 17 || t.Code == 21) && t.IsValueType && t.TypeDef >= 0)
		{
			TypeLayout typeLayout = (layout = Layout(t));
			size = typeLayout.Size;
			if (typeLayout.IsEnum)
			{
				return PassKind.Int;
			}
			if (typeLayout.IsHfa)
			{
				return PassKind.Hfa;
			}
			if (size <= 16)
			{
				return PassKind.SmallStruct;
			}
			return PassKind.LargeStruct;
		}
		size = SizeOf(t, out var _, out var _);
		return PassKind.Int;
	}

	public List<ArgSlot> AssignArguments(MethodSig sig)
	{
		List<ArgSlot> slots = new List<ArgSlot>();
		int ngrn = 0;
		int nsrn = 0;
		int stack = 0;
		if (!sig.IsStatic)
		{
			Place("this", new TypeRef
			{
				Code = (byte)(P.Types[sig.DeclaringType].IsValueType ? 17 : 18),
				TypeDef = sig.DeclaringType,
				ByRef = P.Types[sig.DeclaringType].IsValueType
			}, isThis: true);
		}
		ParamSig[] array = sig.Params;
		foreach (ParamSig paramSig in array)
		{
			Place(paramSig.Name, paramSig.Type, isThis: false);
		}
		return slots;
		void Place(string name, TypeRef type, bool isThis)
		{
			int size;
			TypeLayout layout;
			ArgLoc loc;
			switch (Classify(type, out size, out layout))
			{
			case PassKind.Float:
			case PassKind.Double:
				if (nsrn < 8)
				{
					loc = new FloatRegLoc(nsrn++);
				}
				else
				{
					loc = new StackLoc(stack);
					stack += 8;
				}
				break;
			case PassKind.Hfa:
				if (nsrn + layout.HfaCount <= 8)
				{
					loc = new HfaLoc(nsrn, layout.HfaCount, layout.HfaDouble);
					nsrn += layout.HfaCount;
				}
				else
				{
					nsrn = 8;
					loc = new StackLoc(stack);
					stack += (size + 7) / 8 * 8;
				}
				break;
			case PassKind.SmallStruct:
			{
				int num = (size + 7) / 8;
				if (ngrn + num <= 8)
				{
					loc = ((num == 1) ? ((ArgLoc)new IntRegLoc(ngrn)) : ((ArgLoc)new IntPairLoc(ngrn, num)));
					ngrn += num;
				}
				else
				{
					ngrn = 8;
					loc = new StackLoc(stack);
					stack += num * 8;
				}
				break;
			}
			case PassKind.LargeStruct:
				if (ngrn < 8)
				{
					loc = new IndirectLoc(ngrn++);
				}
				else
				{
					loc = new StackLoc(stack);
					stack += 8;
				}
				break;
			default:
				if (ngrn < 8)
				{
					loc = new IntRegLoc(ngrn++);
				}
				else
				{
					loc = new StackLoc(stack);
					stack += 8;
				}
				break;
			}
			slots.Add(new ArgSlot(name, type, loc, isThis));
		}
	}

	public int ArgumentRegisterCount(IReadOnlyList<ArgSlot> slots)
	{
		return slots.Select(delegate(ArgSlot s)
		{
			ArgLoc loc = s.Loc;
			if (loc is IntRegLoc intRegLoc)
			{
				return intRegLoc.Reg + 1;
			}
			if (loc is IntPairLoc intPairLoc)
			{
				return intPairLoc.FirstReg + intPairLoc.Count;
			}
			return (loc is IndirectLoc indirectLoc) ? (indirectLoc.Reg + 1) : 0;
		}).DefaultIfEmpty(0).Max();
	}
}
