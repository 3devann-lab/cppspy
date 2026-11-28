using System.Collections.Generic;

namespace CppSpy.Core.Il2Cpp;

public sealed class TypeInfo
{
	public required int Index { get; init; }

	public required string RawName { get; init; }

	public required string Namespace { get; set; }

	public required int ImageIndex { get; init; }

	public int DeclaringIndex { get; set; } = -1;

	public List<int> Nested { get; } = new List<int>();

	public required TypeDef Def { get; init; }

	public string Name => TypeTable.StripArity(RawName);

	public int Arity => TypeTable.Arity(RawName);

	public bool IsInterface => (Def.Flags & 0x20) != 0;

	public bool IsEnum => Def.IsEnum;

	public bool IsValueType => Def.IsValueType;

	public bool IsAbstract => (Def.Flags & 0x80) != 0;

	public bool IsSealed => (Def.Flags & 0x100) != 0;
}
