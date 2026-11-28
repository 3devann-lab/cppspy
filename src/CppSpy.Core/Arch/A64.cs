namespace CppSpy.Core.Arch;

public static class A64
{
	public const uint Nop = 3573751839u;

	public static bool IsBl(uint w)
	{
		return (w & 0xFC000000u) == 2483027968u;
	}

	public static bool IsB(uint w)
	{
		return (w & 0xFC000000u) == 335544320;
	}

	public static bool IsBCond(uint w)
	{
		return (w & 0xFF000010u) == 1409286144;
	}

	public static bool IsCbzCbnz(uint w)
	{
		return (w & 0x7E000000) == 872415232;
	}

	public static bool IsTbzTbnz(uint w)
	{
		return (w & 0x7E000000) == 905969664;
	}

	public static bool IsBr(uint w)
	{
		return (w & 0xFFFFFC1Fu) == 3592355840u;
	}

	public static bool IsBlr(uint w)
	{
		return (w & 0xFFFFFC1Fu) == 3594452992u;
	}

	public static bool IsRet(uint w)
	{
		return (w & 0xFFFFFC1Fu) == 3596550144u;
	}

	public static bool IsAdrp(uint w)
	{
		return (w & 0x9F000000u) == 2415919104u;
	}

	public static bool IsAdr(uint w)
	{
		return (w & 0x9F000000u) == 268435456;
	}

	public static bool IsAddImm64(uint w)
	{
		return (w & 0xFF800000u) == 2432696320u;
	}

	public static bool IsLdrImm64(uint w)
	{
		return (w & 0xFFC00000u) == 4181721088u;
	}

	public static bool IsLdrImm32(uint w)
	{
		return (w & 0xFFC00000u) == 3107979264u;
	}

	public static bool IsLdrLiteral(uint w)
	{
		return (w & 0xBF000000u) == 402653184;
	}

	public static bool IsBtiOrHint(uint w)
	{
		return (w & 0xFFFFF01Fu) == 3573751839u;
	}

	public static int Rd(uint w)
	{
		return (int)(w & 0x1F);
	}

	public static int Rn(uint w)
	{
		return (int)((w >> 5) & 0x1F);
	}

	public static int Rt2(uint w)
	{
		return (int)((w >> 10) & 0x1F);
	}

	public static ulong? BranchTarget(ulong pc, uint w)
	{
		long num;
		if (IsB(w) || IsBl(w))
		{
			num = SignExtend(w & 0x3FFFFFF, 26) * 4;
		}
		else if (IsBCond(w) || IsCbzCbnz(w))
		{
			num = SignExtend((w >> 5) & 0x7FFFF, 19) * 4;
		}
		else
		{
			if (!IsTbzTbnz(w))
			{
				return null;
			}
			num = SignExtend((w >> 5) & 0x3FFF, 14) * 4;
		}
		return pc + (ulong)num;
	}

	public static ulong AdrpTarget(ulong pc, uint w)
	{
		long num = SignExtend(((w >> 29) & 3) | (((w >> 5) & 0x7FFFF) << 2), 21) << 12;
		return (pc & 0xFFFFFFFFFFFFF000uL) + (ulong)num;
	}

	public static ulong AdrTarget(ulong pc, uint w)
	{
		long num = SignExtend(((w >> 29) & 3) | (((w >> 5) & 0x7FFFF) << 2), 21);
		return pc + (ulong)num;
	}

	public static ulong LdrLiteralTarget(ulong pc, uint w)
	{
		return pc + (ulong)(SignExtend((w >> 5) & 0x7FFFF, 19) * 4);
	}

	public static uint AddImmValue(uint w)
	{
		return ((w >> 10) & 0xFFF) << ((((w >> 22) & 1) != 0) ? 12 : 0);
	}

	public static uint LdrImm64Offset(uint w)
	{
		return ((w >> 10) & 0xFFF) * 8;
	}

	public static uint LdrImm32Offset(uint w)
	{
		return ((w >> 10) & 0xFFF) * 4;
	}

	public static long SignExtend(uint value, int bits)
	{
		long num = value;
		long num2 = 1L << bits - 1;
		return (num ^ num2) - num2;
	}
}
