namespace CppSpy.Core.Il2Cpp;

public sealed class MethodInfo
{
	public required int Index { get; init; }

	public required int TypeIndex { get; init; }

	public required string Name { get; init; }

	public required MethodDef Def { get; init; }

	public ulong Address { get; set; }

	public bool IsStatic => (Def.Flags & 0x10) != 0;

	public bool IsVirtual => (Def.Flags & 0x40) != 0;

	public bool IsAbstract => (Def.Flags & 0x400) != 0;

	public bool IsConstructor
	{
		get
		{
			string name = Name;
			if (name == ".ctor" || name == ".cctor")
			{
				return true;
			}
			return false;
		}
	}
}
