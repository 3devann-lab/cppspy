using System.Collections.Generic;

namespace CppSpy.Core;

public sealed class Function
{
	private List<Instruction>? _instructions;

	private List<BasicBlock>? _blocks;

	public required ulong Addr { get; init; }

	public ulong Size { get; set; }

	public required string Name { get; set; }

	public string? Demangled { get; set; }

	public string? UserName { get; set; }

	public string? Note { get; set; }

	public bool FromSymbol { get; init; }

	public bool IsPlt { get; init; }

	public int Il2CppMethod { get; set; } = -1;

	public int Il2CppGeneric { get; set; } = -1;

	public List<Instruction> Instructions => _instructions ?? (_instructions = new List<Instruction>());

	public List<BasicBlock> BasicBlocks => _blocks ?? (_blocks = new List<BasicBlock>());

	public bool IsDisassembled
	{
		get
		{
			List<Instruction> instructions = _instructions;
			if (instructions != null)
			{
				return instructions.Count > 0;
			}
			return false;
		}
	}

	public string? PseudoC { get; set; }

	public string DisplayName => UserName ?? Demangled ?? Name;

	public ulong End => Addr + Size;

	public bool Contains(ulong addr)
	{
		if (addr >= Addr)
		{
			return addr < End;
		}
		return false;
	}
}
