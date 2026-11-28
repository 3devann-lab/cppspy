using System.Collections.Generic;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class DecompilerEnvironment
{
	public Il2CppProgram Program { get; }

	public Il2CppModel Model { get; }

	public BinaryImage Image { get; }

	public RuntimeRoles Roles { get; }

	public NoReturnOracle NoReturn { get; }

	public Dictionary<int, GenericMethodInfo> GenericBySpec { get; } = new Dictionary<int, GenericMethodInfo>();

	public Dictionary<ulong, (Il2CppProgram.UsageKind Kind, int Index)> Slots { get; } = new Dictionary<ulong, (Il2CppProgram.UsageKind, int)>();

	public ClassLayoutInfo Class { get; set; } = ClassLayoutInfo.Default;

	public int FindMethod(int typeDef, string name)
	{
		if (typeDef < 0 || typeDef >= Program.Meta.Types.Length)
		{
			return -1;
		}
		TypeDef typeDef2 = Program.Meta.Types[typeDef];
		for (int i = 0; i < typeDef2.MethodCount; i++)
		{
			int num = typeDef2.MethodStart + i;
			if (num >= 0 && num < Program.Methods.Length && Program.Methods[num].Name == name)
			{
				return num;
			}
		}
		return -1;
	}

	public GenericMethodInfo? GenericOf(int specIndex)
	{
		if (specIndex >= 0)
		{
			if (!GenericBySpec.TryGetValue(specIndex, out GenericMethodInfo value))
			{
				return Program.Spec(specIndex);
			}
			return value;
		}
		return null;
	}

	public DecompilerEnvironment(Il2CppProgram program)
	{
		Program = program;
		Image = program.Image;
		Model = new Il2CppModel(program);
		Roles = new RuntimeRoles(Image);
		NoReturn = new NoReturnOracle(Image, Roles);
		GenericMethodInfo[] genericMethods = program.GenericMethods;
		foreach (GenericMethodInfo genericMethodInfo in genericMethods)
		{
			GenericBySpec[genericMethodInfo.SpecIndex] = genericMethodInfo;
		}
		foreach (var (key, item, item2) in program.UsageSlots())
		{
			Slots[key] = (item, item2);
		}
	}

	public string StringLiteral(int index)
	{
		return Program.Meta.GetStringLiteral(index);
	}
}
