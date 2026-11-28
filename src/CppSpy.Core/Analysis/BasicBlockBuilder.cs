using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Analysis;

public static class BasicBlockBuilder
{
	public static IReadOnlyList<BasicBlock> Build(Function fn)
	{
		fn.BasicBlocks.Clear();
		List<Instruction> instructions = fn.Instructions;
		if (instructions.Count == 0)
		{
			return fn.BasicBlocks;
		}
		uint[] array = instructions.Select(WordOf).ToArray();
		SortedSet<ulong> sortedSet = new SortedSet<ulong> { instructions[0].Addr };
		for (int i = 0; i < instructions.Count; i++)
		{
			uint w = array[i];
			bool num = EndsBlock(w);
			ulong? num2 = A64.BranchTarget(instructions[i].Addr, w);
			if (num2.HasValue)
			{
				ulong valueOrDefault = num2.GetValueOrDefault();
				if (!A64.IsBl(w) && fn.Contains(valueOrDefault))
				{
					sortedSet.Add(valueOrDefault);
				}
			}
			if (num && i + 1 < instructions.Count)
			{
				sortedSet.Add(instructions[i + 1].Addr);
			}
		}
		List<(int, int, List<BlockEdge>)> list = new List<(int, int, List<BlockEdge>)>();
		int item = 0;
		for (int j = 0; j < instructions.Count; j++)
		{
			if (j + 1 != instructions.Count && !sortedSet.Contains(instructions[j + 1].Addr))
			{
				continue;
			}
			List<BlockEdge> list2 = new List<BlockEdge>();
			uint w2 = array[j];
			ulong addr = instructions[j].Addr;
			ulong target = addr + 4;
			bool flag = j + 1 < instructions.Count;
			ulong? num3 = A64.BranchTarget(addr, w2);
			if (A64.IsB(w2))
			{
				if (num3.HasValue)
				{
					ulong valueOrDefault2 = num3.GetValueOrDefault();
					if (fn.Contains(valueOrDefault2))
					{
						list2.Add(new BlockEdge(valueOrDefault2, EdgeKind.Unconditional));
					}
				}
			}
			else if (A64.IsBCond(w2) || A64.IsCbzCbnz(w2) || A64.IsTbzTbnz(w2))
			{
				if (num3.HasValue)
				{
					ulong valueOrDefault3 = num3.GetValueOrDefault();
					if (fn.Contains(valueOrDefault3))
					{
						list2.Add(new BlockEdge(valueOrDefault3, EdgeKind.ConditionalTrue));
					}
				}
				if (flag)
				{
					list2.Add(new BlockEdge(target, EdgeKind.ConditionalFalse));
				}
			}
			else if (!A64.IsRet(w2) && !A64.IsBr(w2) && flag)
			{
				list2.Add(new BlockEdge(target, EdgeKind.Fallthrough));
			}
			list.Add((item, j, list2));
			item = j + 1;
		}
		HashSet<ulong> hashSet = new HashSet<ulong> { instructions[0].Addr };
		foreach (var item2 in list)
		{
			foreach (BlockEdge item3 in item2.Item3)
			{
				hashSet.Add(item3.Target);
			}
		}
		int num4 = -1;
		for (int k = 0; k < list.Count; k++)
		{
			ulong addr2 = instructions[list[k].Item1].Addr;
			if (!hashSet.Contains(addr2) && num4 >= 0)
			{
				list[num4].Item3.Add(new BlockEdge(addr2, EdgeKind.Indirect));
			}
			if (A64.IsBr(array[list[k].Item2]))
			{
				num4 = k;
			}
		}
		foreach (var (num5, num6, edges) in list)
		{
			fn.BasicBlocks.Add(new BasicBlock(instructions[num5].Addr, instructions[num6].Addr + 4, edges)
			{
				Instructions = instructions.Skip(num5).Take(num6 - num5 + 1).ToList()
			});
		}
		return fn.BasicBlocks;
	}

	public static string ToDot(Function fn)
	{
		if (fn.BasicBlocks.Count == 0)
		{
			Build(fn);
		}
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(12, 1, stringBuilder2);
		handler.AppendLiteral("digraph \"");
		handler.AppendFormatted(Escape(fn.DisplayName));
		handler.AppendLiteral("\" {");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder.AppendLine("  node [shape=box, fontname=\"Consolas\", fontsize=10];");
		foreach (BasicBlock basicBlock in fn.BasicBlocks)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(13, 1, stringBuilder2);
			handler.AppendLiteral("  \"");
			handler.AppendFormatted(basicBlock.Start, "X");
			handler.AppendLiteral("\" [label=\"");
			stringBuilder4.Append(ref handler);
			foreach (Instruction instruction in basicBlock.Instructions)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder5 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(5, 3, stringBuilder2);
				handler.AppendFormatted(instruction.Addr, "X");
				handler.AppendLiteral("  ");
				handler.AppendFormatted(Escape(instruction.Mnemonic));
				handler.AppendLiteral(" ");
				handler.AppendFormatted(Escape(instruction.OpStr));
				handler.AppendLiteral("\\l");
				stringBuilder5.Append(ref handler);
			}
			stringBuilder.AppendLine("\"];");
		}
		foreach (BasicBlock basicBlock2 in fn.BasicBlocks)
		{
			foreach (BlockEdge edge in basicBlock2.Edges)
			{
				string value = edge.Kind switch
				{
					EdgeKind.ConditionalTrue => "darkgreen", 
					EdgeKind.ConditionalFalse => "red", 
					EdgeKind.Indirect => "purple", 
					_ => "blue", 
				};
				string value2 = ((edge.Kind == EdgeKind.Indirect) ? ", style=dashed" : "");
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(20, 4, stringBuilder2);
				handler.AppendLiteral("  \"");
				handler.AppendFormatted(basicBlock2.Start, "X");
				handler.AppendLiteral("\" -> \"");
				handler.AppendFormatted(edge.Target, "X");
				handler.AppendLiteral("\" [color=");
				handler.AppendFormatted(value);
				handler.AppendFormatted(value2);
				handler.AppendLiteral("];");
				stringBuilder6.AppendLine(ref handler);
			}
		}
		stringBuilder.AppendLine("}");
		return stringBuilder.ToString();
	}

	private static bool EndsBlock(uint w)
	{
		if (!A64.IsB(w) && !A64.IsBCond(w) && !A64.IsCbzCbnz(w) && !A64.IsTbzTbnz(w) && !A64.IsBr(w))
		{
			return A64.IsRet(w);
		}
		return true;
	}

	private static uint WordOf(Instruction i)
	{
		if (i.Bytes.Length != 4)
		{
			return 0u;
		}
		return BinaryPrimitives.ReadUInt32LittleEndian(i.Bytes);
	}

	private static string Escape(string s)
	{
		return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
	}
}
