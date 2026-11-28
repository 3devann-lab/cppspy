using System;
using System.Buffers.Binary;
using System.Linq;
using System.Threading;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Analysis;

public static class XRefBuilder
{
	private const int PairWindow = 8;

	public static XRefIndex Build(BinaryImage image, CancellationToken ct = default(CancellationToken))
	{
		XRefIndex xRefIndex = new XRefIndex();
		foreach (Function item in image.Functions.OrderBy((Function f) => f.Addr))
		{
			ct.ThrowIfCancellationRequested();
			if (!item.IsPlt && item.Size != 0L)
			{
				ReadOnlyMemory<byte>? readOnlyMemory = image.ReadAt(item.Addr, (int)Math.Min(item.Size, 2147483647uL));
				if (readOnlyMemory.HasValue)
				{
					ScanFunction(image, item, readOnlyMemory.GetValueOrDefault().Span, xRefIndex);
				}
			}
		}
		xRefIndex.Freeze();
		return xRefIndex;
	}

	private static void ScanFunction(BinaryImage image, Function fn, ReadOnlySpan<byte> code, XRefIndex index)
	{
		Span<ulong> span = stackalloc ulong[32];
		Span<int> pageAt = stackalloc int[32];
		pageAt.Fill(int.MinValue);
		int num = code.Length / 4;
		for (int i = 0; i < num; i++)
		{
			ulong num2 = fn.Addr + (ulong)((long)i * 4L);
			uint w = BinaryPrimitives.ReadUInt32LittleEndian(code.Slice(i * 4));
			ulong? num3 = A64.BranchTarget(num2, w);
			if (num3.HasValue)
			{
				ulong valueOrDefault = num3.GetValueOrDefault();
				XRefKind kind = ((!A64.IsBl(w)) ? XRefKind.Jump : XRefKind.Call);
				index.Add(num2, valueOrDefault, kind);
			}
			else if (A64.IsAdrp(w))
			{
				int index2 = A64.Rd(w);
				span[index2] = A64.AdrpTarget(num2, w);
				pageAt[index2] = i;
			}
			else if (A64.IsAdr(w))
			{
				AddData(image, index, fn, num2, A64.AdrTarget(num2, w));
			}
			else if (A64.IsLdrLiteral(w))
			{
				AddData(image, index, fn, num2, A64.LdrLiteralTarget(num2, w));
			}
			else if (A64.IsAddImm64(w) && Live(pageAt, A64.Rn(w), i))
			{
				AddData(image, index, fn, num2, span[A64.Rn(w)] + A64.AddImmValue(w));
				pageAt[A64.Rn(w)] = int.MinValue;
			}
			else if ((A64.IsLdrImm64(w) || A64.IsLdrImm32(w)) && Live(pageAt, A64.Rn(w), i))
			{
				uint num4 = (A64.IsLdrImm64(w) ? A64.LdrImm64Offset(w) : A64.LdrImm32Offset(w));
				AddData(image, index, fn, num2, span[A64.Rn(w)] + num4);
				pageAt[A64.Rn(w)] = int.MinValue;
			}
		}
	}

	private static bool Live(Span<int> pageAt, int reg, int i)
	{
		int num = i - pageAt[reg];
		if (num > 0)
		{
			return num <= 8;
		}
		return false;
	}

	private static void AddData(BinaryImage image, XRefIndex index, Function fn, ulong src, ulong dst)
	{
		if (image.VaddrToOffset(dst).HasValue)
		{
			index.Add(src, dst, XRefKind.Data);
		}
	}
}
