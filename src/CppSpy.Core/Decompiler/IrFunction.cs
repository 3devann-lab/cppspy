using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class IrFunction
{
	public required ulong Addr { get; init; }

	public ulong End { get; set; }

	public List<Block> Blocks { get; } = new List<Block>();

	public Block Entry => Blocks[0];

	public Dictionary<(RegClass, int), Var> ArchVars { get; } = new Dictionary<(RegClass, int), Var>();

	public Dictionary<(RegClass, int), Var> EntryVars { get; } = new Dictionary<(RegClass, int), Var>();

	public int Unliftable { get; set; }

	public List<string> Notes { get; } = new List<string>();

	public long? FramePointer { get; set; }

	public Var Arch(RegClass cls, int reg)
	{
		if (!ArchVars.TryGetValue((cls, reg), out Var value))
		{
			value = (ArchVars[(cls, reg)] = new Var(cls, reg));
		}
		return value;
	}
}
