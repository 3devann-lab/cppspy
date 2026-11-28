using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CppSpy.Core.Analysis;

namespace CppSpy.Core.Il2Cpp;

public sealed class Il2CppProgram
{
	public enum UsageKind
	{
		None,
		TypeInfo,
		Type,
		MethodDef,
		FieldInfo,
		StringLiteral,
		MethodRef
	}

	private ProgramIndex? _index;

	private readonly ConcurrentDictionary<int, GenericMethodInfo?> _specs = new ConcurrentDictionary<int, GenericMethodInfo>();

	private bool? _looksBeeByteObfuscated;

	private Dictionary<int, string>? _friendlyFieldNames;

	public required BinaryImage Image { get; init; }

	public required Il2CppMetadata Meta { get; init; }

	public required Il2CppRegistration Reg { get; init; }

	public required PtrReader Rd { get; init; }

	public required TypeTable TypeTable { get; init; }

	public required ImageInfo[] Images { get; init; }

	public required TypeInfo[] Types { get; init; }

	public required MethodInfo[] Methods { get; init; }

	public GenericMethodInfo[] GenericMethods { get; private set; } = Array.Empty<GenericMethodInfo>();

	public ProgramIndex Index => _index ?? (_index = new ProgramIndex(this));

	public Dictionary<ulong, int> MethodByAddress { get; } = new Dictionary<ulong, int>();

	public Dictionary<ulong, GenericMethodInfo> GenericByAddress { get; } = new Dictionary<ulong, GenericMethodInfo>();

	public bool LooksBeeByteObfuscated
	{
		get
		{
			bool valueOrDefault = _looksBeeByteObfuscated == true;
			if (!_looksBeeByteObfuscated.HasValue)
			{
				valueOrDefault = BeeByteHeuristics.LooksObfuscated(this);
				_looksBeeByteObfuscated = valueOrDefault;
				return valueOrDefault;
			}
			return valueOrDefault;
		}
	}

	public static Result<Il2CppProgram> Build(BinaryImage image, Il2CppMetadata md)
	{
		Result<Il2CppRegistration> result = RegistrationFinder.Find(image, md);
		if (!result.IsOk)
		{
			return Result<Il2CppProgram>.Fail(result.Error);
		}
		Il2CppRegistration value = result.Value;
		PtrReader rd = new PtrReader(image);
		TypeTable typeTable = new TypeTable(rd, value, md);
		Dictionary<string, CodeGenModule> dictionary = value.Modules.ToDictionary<CodeGenModule, string>((CodeGenModule m) => m.Name, StringComparer.Ordinal);
		ImageInfo[] array = new ImageInfo[md.Images.Length];
		for (int num = 0; num < array.Length; num++)
		{
			ImageDef imageDef = md.Images[num];
			string text = md.GetString(imageDef.NameIndex);
			array[num] = new ImageInfo
			{
				Index = num,
				Name = text,
				FirstType = imageDef.TypeStart,
				TypeCount = (int)imageDef.TypeCount,
				Module = dictionary.GetValueOrDefault(text)
			};
		}
		TypeInfo[] array2 = new TypeInfo[md.Types.Length];
		for (int num2 = 0; num2 < array.Length; num2++)
		{
			for (int num3 = array[num2].FirstType; num3 < array[num2].FirstType + array[num2].TypeCount && num3 < array2.Length; num3++)
			{
				array2[num3] = MakeType(md, num3, num2);
			}
		}
		for (int num4 = 0; num4 < array2.Length; num4++)
		{
			ref TypeInfo reference = ref array2[num4];
			if (reference == null)
			{
				reference = MakeType(md, num4, -1);
			}
		}
		for (int num5 = 0; num5 < array2.Length; num5++)
		{
			TypeDef typeDef = md.Types[num5];
			for (int num6 = 0; num6 < typeDef.NestedTypeCount; num6++)
			{
				int num7 = typeDef.NestedTypesStart + num6;
				if (num7 >= 0 && num7 < md.NestedTypes.Length)
				{
					int num8 = md.NestedTypes[num7];
					if (num8 >= 0 && num8 < array2.Length)
					{
						array2[num8].DeclaringIndex = num5;
						array2[num5].Nested.Add(num8);
					}
				}
			}
		}
		for (int num9 = 0; num9 < array2.Length; num9++)
		{
			int num10 = num9;
			int num11 = 0;
			while (array2[num10].DeclaringIndex >= 0 && num11++ < 16)
			{
				num10 = array2[num10].DeclaringIndex;
			}
			if (num10 != num9)
			{
				array2[num9].Namespace = array2[num10].Namespace;
			}
		}
		MethodInfo[] array3 = new MethodInfo[md.Methods.Length];
		for (int num12 = 0; num12 < array2.Length; num12++)
		{
			TypeDef typeDef2 = md.Types[num12];
			for (int num13 = 0; num13 < typeDef2.MethodCount; num13++)
			{
				int num14 = typeDef2.MethodStart + num13;
				if (num14 >= 0 && num14 < array3.Length)
				{
					MethodDef def = md.Methods[num14];
					array3[num14] = new MethodInfo
					{
						Index = num14,
						TypeIndex = num12,
						Name = md.GetString(def.NameIndex),
						Def = def
					};
				}
			}
		}
		for (int num15 = 0; num15 < array3.Length; num15++)
		{
			ref MethodInfo reference2 = ref array3[num15];
			if (reference2 == null)
			{
				reference2 = new MethodInfo
				{
					Index = num15,
					TypeIndex = md.Methods[num15].DeclaringType,
					Name = md.GetString(md.Methods[num15].NameIndex),
					Def = md.Methods[num15]
				};
			}
		}
		Il2CppProgram obj = new Il2CppProgram
		{
			Image = image,
			Meta = md,
			Reg = value,
			Rd = rd,
			TypeTable = typeTable,
			Images = array,
			Types = array2,
			Methods = array3
		};
		obj.ResolveMethodPointers();
		obj.ResolveGenericMethods();
		return Result<Il2CppProgram>.Ok(obj);
	}

	private static TypeInfo MakeType(Il2CppMetadata md, int t, int imageIndex)
	{
		return new TypeInfo
		{
			Index = t,
			RawName = md.GetString(md.Types[t].NameIndex),
			Namespace = md.GetString(md.Types[t].NamespaceIndex),
			ImageIndex = imageIndex,
			Def = md.Types[t]
		};
	}

	private void ResolveMethodPointers()
	{
		ImageInfo[] images = Images;
		foreach (ImageInfo imageInfo in images)
		{
			CodeGenModule module = imageInfo.Module;
			if ((object)module == null)
			{
				continue;
			}
			for (int j = imageInfo.FirstType; j < imageInfo.FirstType + imageInfo.TypeCount && j < Types.Length; j++)
			{
				TypeDef typeDef = Meta.Types[j];
				for (int k = 0; k < typeDef.MethodCount; k++)
				{
					int num = typeDef.MethodStart + k;
					if (num < 0 || num >= Methods.Length)
					{
						continue;
					}
					uint num2 = Methods[num].Def.Token & 0xFFFFFF;
					if (num2 != 0 && num2 <= module.MethodPointerCount)
					{
						ulong num3 = Rd.Ptr(module.MethodPointers + (num2 - 1) * 8);
						if (num3 != 0L && Rd.IsExecutable(num3))
						{
							Methods[num].Address = num3;
							MethodByAddress.TryAdd(num3, num);
						}
					}
				}
			}
		}
	}

	private void ResolveGenericMethods()
	{
		if (Reg.MethodSpecsCount <= 0 || Reg.GenericMethodTableCount <= 0 || Reg.GenericMethodPointers == 0L)
		{
			return;
		}
		List<GenericMethodInfo> list = new List<GenericMethodInfo>();
		for (long num = 0L; num < Reg.GenericMethodTableCount; num++)
		{
			ulong num2 = Reg.GenericMethodTable + (ulong)(num * 16);
			if (!Rd.IsMapped(num2, 16))
			{
				break;
			}
			int num3 = Rd.I32(num2);
			int num4 = Rd.I32(num2 + 4);
			if (num3 < 0 || num3 >= Reg.MethodSpecsCount || num4 < 0 || num4 >= Reg.GenericMethodPointersCount)
			{
				continue;
			}
			ulong num5 = Rd.Ptr(Reg.GenericMethodPointers + (ulong)((long)num4 * 8L));
			if (num5 != 0L && Rd.IsExecutable(num5))
			{
				ulong num6 = Reg.MethodSpecs + (ulong)((long)num3 * 12L);
				int num7 = Rd.I32(num6);
				int instIndex = Rd.I32(num6 + 4);
				int instIndex2 = Rd.I32(num6 + 8);
				if (num7 >= 0 && num7 < Methods.Length)
				{
					GenericMethodInfo genericMethodInfo = new GenericMethodInfo
					{
						SpecIndex = num3,
						MethodDefIndex = num7,
						Address = num5,
						ClassArgs = GenericInstArgs(instIndex),
						MethodArgs = GenericInstArgs(instIndex2)
					};
					list.Add(genericMethodInfo);
					GenericByAddress.TryAdd(num5, genericMethodInfo);
				}
			}
		}
		GenericMethods = list.ToArray();
	}

	public GenericMethodInfo? Spec(int specIndex)
	{
		return _specs.GetOrAdd(specIndex, delegate(int i)
		{
			if (i < 0 || i >= Reg.MethodSpecsCount || Reg.MethodSpecs == 0L)
			{
				return (GenericMethodInfo?)null;
			}
			ulong num = Reg.MethodSpecs + (ulong)((long)i * 12L);
			if (!Rd.IsMapped(num, 12))
			{
				return (GenericMethodInfo?)null;
			}
			int num2 = Rd.I32(num);
			int instIndex = Rd.I32(num + 4);
			int instIndex2 = Rd.I32(num + 8);
			return (num2 < 0 || num2 >= Methods.Length) ? null : new GenericMethodInfo
			{
				SpecIndex = i,
				MethodDefIndex = num2,
				ClassArgs = GenericInstArgs(instIndex),
				MethodArgs = GenericInstArgs(instIndex2)
			};
		});
	}

	private TypeRef[] GenericInstArgs(int instIndex)
	{
		if (instIndex < 0 || instIndex >= Reg.GenericInstsCount)
		{
			return Array.Empty<TypeRef>();
		}
		ulong num = Rd.Ptr(Reg.GenericInsts + (ulong)((long)instIndex * 8L));
		uint num2 = Rd.U32(num);
		ulong num3 = Rd.Ptr(num + 8);
		TypeRef[] array = new TypeRef[num2];
		for (uint num4 = 0u; num4 < num2; num4++)
		{
			array[num4] = TypeTable.Decode(Rd.Ptr(num3 + num4 * 8));
		}
		return array;
	}

	public string FieldDisplayName(int fieldIndex)
	{
		if (fieldIndex < 0 || fieldIndex >= Meta.Fields.Length)
		{
			return "field";
		}
		string text = Meta.GetString(Meta.Fields[fieldIndex].NameIndex);
		if (!LooksBeeByteObfuscated || !BeeByteHeuristics.LooksGarbled(text))
		{
			return text;
		}
		if (_friendlyFieldNames == null)
		{
			_friendlyFieldNames = BuildFriendlyFieldNames();
		}
		if (!_friendlyFieldNames.TryGetValue(fieldIndex, out string value))
		{
			return text;
		}
		return value;
	}

	private Dictionary<int, string> BuildFriendlyFieldNames()
	{
		Dictionary<int, string> dictionary = new Dictionary<int, string>();
		for (int i = 0; i < Types.Length; i++)
		{
			TypeDef typeDef = Meta.Types[i];
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			for (int j = 0; j < typeDef.FieldCount; j++)
			{
				int num = typeDef.FieldStart + j;
				if (num >= 0 && num < Meta.Fields.Length && BeeByteHeuristics.LooksGarbled(Meta.GetString(Meta.Fields[num].NameIndex)))
				{
					string text = BeeByteHeuristics.NameFor(TypeTable.Get(Meta.Fields[num].TypeIndex), this);
					string text2 = text;
					int num2 = 2;
					while (!hashSet.Add(text2))
					{
						text2 = text + num2;
						num2++;
					}
					dictionary[num] = text2;
				}
			}
		}
		return dictionary;
	}

	public string TypeName(int typeDef, bool full = true)
	{
		return TypeTable.DefinitionName(typeDef, full, withGenericParams: true);
	}

	public string MethodSymbol(MethodInfo m)
	{
		string text = Types[m.TypeIndex].Namespace;
		string text2 = TypeTable.DefinitionName(m.TypeIndex, full: false, withGenericParams: false);
		return ((text.Length > 0) ? (text + ".") : "") + text2 + "$$" + m.Name;
	}

	public string MethodDisplay(MethodInfo m)
	{
		string text = Types[m.TypeIndex].Namespace;
		string text2 = TypeTable.DefinitionName(m.TypeIndex, full: false, withGenericParams: false);
		return ((text.Length > 0) ? (text + ".") : "") + text2 + "." + m.Name;
	}

	public string GenericMethodDisplay(GenericMethodInfo g)
	{
		MethodInfo methodInfo = Methods[g.MethodDefIndex];
		StringBuilder stringBuilder = new StringBuilder();
		TypeInfo typeInfo = Types[methodInfo.TypeIndex];
		if (typeInfo.Namespace.Length > 0)
		{
			stringBuilder.Append(typeInfo.Namespace).Append('.');
		}
		stringBuilder.Append(TypeTable.DefinitionName(methodInfo.TypeIndex, full: false, withGenericParams: false));
		if (g.ClassArgs.Length != 0)
		{
			stringBuilder.Append('<').Append(string.Join(", ", g.ClassArgs.Select((TypeRef a) => TypeTable.Name(a)))).Append('>');
		}
		stringBuilder.Append('.').Append(methodInfo.Name);
		if (g.MethodArgs.Length != 0)
		{
			stringBuilder.Append('<').Append(string.Join(", ", g.MethodArgs.Select((TypeRef a) => TypeTable.Name(a)))).Append('>');
		}
		return stringBuilder.ToString();
	}

	public IReadOnlyList<string> MethodGenericParams(MethodInfo m)
	{
		if (m.Def.GenericContainerIndex < 0 || m.Def.GenericContainerIndex >= Meta.GenericContainers.Length)
		{
			return Array.Empty<string>();
		}
		GenericContainerDef genericContainerDef = Meta.GenericContainers[m.Def.GenericContainerIndex];
		List<string> list = new List<string>();
		for (int i = genericContainerDef.GenericParameterStart; i < genericContainerDef.GenericParameterStart + genericContainerDef.TypeArgc && i < Meta.GenericParams.Length; i++)
		{
			list.Add(Meta.GetString(Meta.GenericParams[i].NameIndex));
		}
		return list;
	}

	public IEnumerable<int> TypeMethods(int typeDef)
	{
		TypeDef td = Meta.Types[typeDef];
		for (int k = 0; k < td.MethodCount; k++)
		{
			yield return td.MethodStart + k;
		}
	}

	public IEnumerable<int> TypeFields(int typeDef)
	{
		TypeDef td = Meta.Types[typeDef];
		for (int k = 0; k < td.FieldCount; k++)
		{
			yield return td.FieldStart + k;
		}
	}

	public int FieldOffset(int typeDef, int fieldInTypeIndex)
	{
		if (Reg.FieldOffsets == 0L || typeDef < 0 || typeDef >= Reg.FieldOffsetsCount)
		{
			return -1;
		}
		ulong num = Rd.Ptr(Reg.FieldOffsets + (ulong)((long)typeDef * 8L));
		if (num == 0L || !Rd.IsMapped(num + (ulong)((long)fieldInTypeIndex * 4L), 4))
		{
			return -1;
		}
		return Rd.I32(num + (ulong)((long)fieldInTypeIndex * 4L));
	}

	public ushort FieldAttributes(int fieldIndex)
	{
		int typeIndex = Meta.Fields[fieldIndex].TypeIndex;
		if (typeIndex < 0 || typeIndex >= TypeTable.Count)
		{
			return 0;
		}
		ulong num = Rd.Ptr(Reg.Types + (ulong)((long)typeIndex * 8L));
		return (ushort)(Rd.U32(num + 8) & 0xFFFF);
	}

	public ushort ParamAttrs(int paramIndex)
	{
		int typeIndex = Meta.Parameters[paramIndex].TypeIndex;
		if (typeIndex < 0 || typeIndex >= TypeTable.Count)
		{
			return 0;
		}
		ulong num = Rd.Ptr(Reg.Types + (ulong)((long)typeIndex * 8L));
		return (ushort)(Rd.U32(num + 8) & 0xFFFF);
	}

	public bool TryDecodeUsage(ulong slotAddr, out UsageKind kind, out int index)
	{
		kind = UsageKind.None;
		index = -1;
		if (Image.Relocations.TryGet(slotAddr, out var value) && value != 0L && Rd.IsMapped(value, 8))
		{
			slotAddr = value;
		}
		if (!Rd.IsMapped(slotAddr, 8))
		{
			return false;
		}
		ulong num = Rd.U64(slotAddr);
		if (num >> 32 != 0L || (num & 1) == 0L)
		{
			return false;
		}
		uint num2 = (uint)(num >> 29);
		if ((num2 < 1 || num2 > 6) ? true : false)
		{
			return false;
		}
		kind = (UsageKind)num2;
		index = (int)((num & 0x1FFFFFFE) >> 1);
		return true;
	}

	public IEnumerable<(ulong Addr, UsageKind Kind, int Index)> UsageSlots()
	{
		foreach (Section sec in Image.Sections.Where((Section s) => s.IsAlloc && s.HasFileData && !s.IsExec && s.Flags.Contains('W') && s.Name.StartsWith(".data", StringComparison.Ordinal)))
		{
			for (ulong a = (sec.Addr + 7) & 0xFFFFFFFFFFFFFFF8uL; a + 8 <= sec.Addr + sec.Size; a += 8)
			{
				if (!Image.Relocations.TryGet(a, out var value))
				{
					ulong num = Rd.U64(a);
					bool flag = num >> 32 != 0L || (num & 1) == 0;
					if (!flag)
					{
						value = num >> 29;
						bool flag2 = ((value < 1 || value > 6) ? true : false);
						flag = flag2;
					}
					if (!flag && TryDecodeUsage(a, out var kind, out var index))
					{
						yield return (Addr: a, Kind: kind, Index: index);
					}
				}
			}
		}
	}

	public string? DescribeUsage(ulong slotAddr)
	{
		if (!TryDecodeUsage(slotAddr, out var kind, out var index))
		{
			return null;
		}
		object obj;
		switch (kind)
		{
		case UsageKind.Type:
			obj = "type ";
			goto IL_0044;
		case UsageKind.TypeInfo:
			obj = "typeinfo ";
			goto IL_0044;
		case UsageKind.MethodDef:
			if (index < 0 || index >= Methods.Length)
			{
				return null;
			}
			return "method " + MethodDisplay(Methods[index]);
		case UsageKind.FieldInfo:
		{
			if (index < 0 || index >= Meta.FieldRefs.Length)
			{
				return null;
			}
			FieldRef fieldRef = Meta.FieldRefs[index];
			TypeRef typeRef = TypeTable.Get(fieldRef.TypeIndex);
			if (typeRef.TypeDef < 0 || fieldRef.FieldIndex < 0 || typeRef.TypeDef >= Meta.Types.Length || Meta.Types[typeRef.TypeDef].FieldStart + fieldRef.FieldIndex >= Meta.Fields.Length)
			{
				return null;
			}
			return "field " + TypeTable.Name(fieldRef.TypeIndex) + "." + FieldDisplayName(Meta.Types[typeRef.TypeDef].FieldStart + fieldRef.FieldIndex);
		}
		case UsageKind.StringLiteral:
			return "\"" + Escape(Meta.GetStringLiteral(index)) + "\"";
		case UsageKind.MethodRef:
		{
			if (index < 0 || index >= Reg.MethodSpecsCount)
			{
				return null;
			}
			int num = Rd.I32(Reg.MethodSpecs + (ulong)((long)index * 12L));
			if (num < 0 || num >= Methods.Length)
			{
				return null;
			}
			return "method " + MethodDisplay(Methods[num]) + "<>";
		}
		default:
			{
				return null;
			}
			IL_0044:
			return (string?)obj + TypeTable.Name(index, full: true);
		}
	}

	private static string Escape(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = ((s.Length > 80) ? s.Substring(0, 80) : s);
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			StringBuilder stringBuilder2 = stringBuilder;
			string value = ((c >= ' ') ? (c switch
			{
				'"' => "\\\"", 
				'\\' => "\\\\", 
				_ => c.ToString(), 
			}) : (c switch
			{
				'\n' => "\\n", 
				'\r' => "\\r", 
				'\t' => "\\t", 
				_ => "?", 
			}));
			stringBuilder2.Append(value);
		}
		if (s.Length > 80)
		{
			stringBuilder.Append("...");
		}
		return stringBuilder.ToString();
	}
}
