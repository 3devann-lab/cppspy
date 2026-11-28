using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Analysis;

public static class PltResolver
{
	private const int Window = 4;

	public static List<Function> Resolve(BinaryImage image)
	{
		List<Function> list = new List<Function>();
		if (image.GotSlots.Count == 0)
		{
			return list;
		}
		foreach (Section item in image.Sections.Where((Section s) => s.Name.StartsWith(".plt", StringComparison.Ordinal) && s.HasFileData && s.Size >= 16))
		{
			ReadOnlyMemory<byte>? readOnlyMemory = image.ReadAt(item.Addr, (int)Math.Min(item.Size, 2147483647uL));
			if (!readOnlyMemory.HasValue)
			{
				continue;
			}
			ReadOnlySpan<byte> span = readOnlyMemory.GetValueOrDefault().Span;
			int num = span.Length / 4;
			for (int num2 = 0; num2 < num; num2++)
			{
				uint w = Word(span, num2);
				if (!A64.IsAdrp(w) || A64.Rd(w) != 16)
				{
					continue;
				}
				for (int num3 = num2 + 1; num3 <= num2 + 4 && num3 < num; num3++)
				{
					uint w2 = Word(span, num3);
					if (!A64.IsLdrImm64(w2) || A64.Rn(w2) != 16 || A64.Rd(w2) != 17)
					{
						continue;
					}
					ulong key = A64.AdrpTarget(item.Addr + (ulong)((long)num2 * 4L), w) + A64.LdrImm64Offset(w2);
					if (image.GotSlots.TryGetValue(key, out Symbol value))
					{
						ulong num4 = item.Addr + (ulong)((long)num2 * 4L);
						if (num2 > 0 && Word(span, num2 - 1) == 3573752927u)
						{
							num4 -= 4;
						}
						int num5;
						for (num5 = num3 + 1; num5 < num && !A64.IsBr(Word(span, num5 - 1)); num5++)
						{
						}
						ulong size = (ulong)((long)item.Addr + (long)num5 * 4L) - num4;
						value.PltAddr = num4;
						list.Add(new Function
						{
							Addr = num4,
							Size = size,
							Name = value.Name + "@plt",
							FromSymbol = true,
							IsPlt = true
						});
						num2 = num5 - 1;
					}
					break;
				}
			}
		}
		return list;
	}

	private static uint Word(ReadOnlySpan<byte> code, int index)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(code.Slice(index * 4));
	}
}
