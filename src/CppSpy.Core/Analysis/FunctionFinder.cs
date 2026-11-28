using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Analysis;

public static class FunctionFinder
{
	private sealed class Coverage
	{
		private readonly ulong[] _starts;

		private readonly ulong[] _ends;

		public Coverage(IEnumerable<Function> functions)
		{
			Function[] source = functions.OrderBy((Function f) => f.Addr).ToArray();
			_starts = source.Select((Function f) => f.Addr).ToArray();
			_ends = source.Select((Function f) => f.End).ToArray();
		}

		public bool Contains(ulong addr)
		{
			int num = Array.BinarySearch(_starts, addr);
			if (num < 0)
			{
				num = ~num - 1;
			}
			if (num >= 0)
			{
				return addr < _ends[num];
			}
			return false;
		}
	}

	private const uint StpFpLrPreMask = 4290805759u;

	private const uint StpFpLrPre = 2843769853u;

	private const uint StpFpLrOffMask = 4290805759u;

	private const uint StpFpLrOff = 2835381245u;

	private const uint SubSpMask = 4286579711u;

	private const uint SubSp = 3506439167u;

	private const uint Paciasp = 3573752639u;

	private const int SubSpLookahead = 6;

	public static List<Function> Find(BinaryImage image)
	{
		List<Section> list = (from s in image.Sections
			where s.IsExec && s.IsAlloc && s.HasFileData && s.Size != 0 && !IsPlt(s)
			orderby s.Addr
			select s).ToList();
		SortedDictionary<ulong, Function> sortedDictionary = new SortedDictionary<ulong, Function>();
		foreach (Function item in PltResolver.Resolve(image))
		{
			sortedDictionary[item.Addr] = item;
		}
		if (list.Count == 0)
		{
			return sortedDictionary.Values.ToList();
		}
		foreach (Symbol definedSymbol in image.DefinedSymbols)
		{
			if (definedSymbol.Kind == SymbolKind.Function && definedSymbol.Addr != 0L)
			{
				ulong num = definedSymbol.Addr & 0xFFFFFFFFFFFFFFFEuL;
				if (InAny(list, num) && !sortedDictionary.ContainsKey(num))
				{
					sortedDictionary[num] = new Function
					{
						Addr = num,
						Size = definedSymbol.Size,
						Name = definedSymbol.Name,
						FromSymbol = true
					};
				}
			}
		}
		foreach (var (num2, size) in EhFrameParser.Parse(image))
		{
			if (!InAny(list, num2))
			{
				continue;
			}
			if (sortedDictionary.TryGetValue(num2, out var value))
			{
				if (value.Size == 0L)
				{
					value.Size = size;
				}
				continue;
			}
			sortedDictionary[num2] = new Function
			{
				Addr = num2,
				Size = size,
				Name = $"sub_{num2:X8}"
			};
		}
		Coverage covered = new Coverage(sortedDictionary.Values.Where((Function f) => f.Size != 0));
		foreach (Section item2 in list)
		{
			ReadOnlyMemory<byte>? readOnlyMemory = image.ReadAt(item2.Addr, (int)Math.Min(item2.Size, 2147483647uL));
			if (!readOnlyMemory.HasValue)
			{
				continue;
			}
			ReadOnlySpan<byte> span = readOnlyMemory.GetValueOrDefault().Span;
			int num3 = span.Length / 4;
			for (int num4 = 0; num4 < num3; num4++)
			{
				ulong num5 = item2.Addr + (ulong)((long)num4 * 4L);
				uint w = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(num4 * 4));
				if (IsPrologue(span, num4, num3, w))
				{
					AddHeuristic(sortedDictionary, covered, num5);
				}
				if (!A64.IsBl(w))
				{
					continue;
				}
				ulong? num6 = A64.BranchTarget(num5, w);
				if (num6.HasValue)
				{
					ulong valueOrDefault = num6.GetValueOrDefault();
					if (InAny(list, valueOrDefault))
					{
						AddHeuristic(sortedDictionary, covered, valueOrDefault);
					}
				}
			}
		}
		List<Function> list2 = sortedDictionary.Values.ToList();
		for (int num7 = 0; num7 < list2.Count; num7++)
		{
			Function fn = list2[num7];
			if (fn.Size == 0L)
			{
				Section section = list.First((Section s) => fn.Addr >= s.Addr && fn.Addr < s.Addr + s.Size);
				ulong num8 = section.Addr + section.Size;
				if (num7 + 1 < list2.Count && list2[num7 + 1].Addr < num8)
				{
					num8 = list2[num7 + 1].Addr;
				}
				fn.Size = num8 - fn.Addr;
			}
		}
		return list2;
	}

	private static bool IsPlt(Section s)
	{
		return s.Name.StartsWith(".plt", StringComparison.Ordinal);
	}

	private static bool InAny(List<Section> secs, ulong addr)
	{
		return secs.Any((Section s) => addr >= s.Addr && addr < s.Addr + s.Size);
	}

	private static void AddHeuristic(SortedDictionary<ulong, Function> byAddr, Coverage covered, ulong addr)
	{
		if ((addr & 3) == 0L && !byAddr.ContainsKey(addr) && !covered.Contains(addr))
		{
			byAddr[addr] = new Function
			{
				Addr = addr,
				Name = $"sub_{addr:X8}"
			};
		}
	}

	private static bool IsPrologue(ReadOnlySpan<byte> code, int index, int words, uint w)
	{
		if ((w & 0xFFC07FFFu) == 2843769853u || w == 3573752639u)
		{
			return true;
		}
		if ((w & 0xFF8003FFu) != 3506439167u)
		{
			return false;
		}
		for (int i = index + 1; i <= index + 6 && i < words; i++)
		{
			uint num = BinaryPrimitives.ReadUInt32LittleEndian(code.Slice(i * 4));
			if ((num & 0xFFC07FFFu) == 2835381245u || (num & 0xFFC07FFFu) == 2843769853u)
			{
				return true;
			}
		}
		return false;
	}
}
