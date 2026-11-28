using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;

namespace CppSpy.Core.Arch;

public static class Arm64Assembler
{
	private sealed class AsmException : Exception
	{
		public AsmException(string message)
			: base(message)
		{
		}
	}

	private readonly record struct Register(uint Num, bool Wide, bool IsSp);

	private static readonly string[] Conditions = new string[16]
	{
		"eq", "ne", "cs", "cc", "mi", "pl", "vs", "vc", "hi", "ls",
		"ge", "lt", "gt", "le", "al", "nv"
	};

	public static Result<byte[]> Assemble(string text, ulong addr)
	{
		List<byte> list = new List<byte>();
		string[] array = text.Split(new char[3] { ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].Trim();
			if (text2.Length != 0)
			{
				Result<uint> result = AssembleOne(text2, addr + (ulong)list.Count);
				if (!result.IsOk)
				{
					return Result<byte[]>.Fail("'" + text2 + "': " + result.Error);
				}
				byte[] array2 = new byte[4];
				BinaryPrimitives.WriteUInt32LittleEndian(array2, result.Value);
				list.AddRange(array2);
			}
		}
		if (list.Count != 0)
		{
			return Result<byte[]>.Ok(list.ToArray());
		}
		return Result<byte[]>.Fail("Nothing to assemble.");
	}

	private static Result<uint> AssembleOne(string line, ulong pc)
	{
		try
		{
			return Result<uint>.Ok(Encode(line, pc));
		}
		catch (AsmException ex)
		{
			return Result<uint>.Fail(ex.Message);
		}
	}

	private static uint Encode(string line, ulong pc)
	{
		int num = line.IndexOfAny(new char[2] { ' ', '\t' });
		string text = ((num < 0) ? line : line.Substring(0, num)).ToLowerInvariant();
		List<string> list = SplitOperands((num < 0) ? "" : line.Substring(num + 1).Trim());
		string text2 = text;
		int num3;
		Register rd2;
		Register rn;
		Register register2;
		long num4;
		int num5;
		string text3;
		uint num6;
		Register register3;
		bool flag;
		bool setFlags;
		Register rd3;
		Register rn2;
		Register register4;
		uint num8;
		Register rn3;
		Register rd4;
		bool flag2;
		Register register5;
		long num10;
		long num11;
		uint num12;
		switch (text2)
		{
		case "nop":
			return 3573751839u;
		case "ret":
			return 0xD65F0000u | ((list.Count > 0) ? (Reg(list[0]).Num << 5) : 960);
		case "br":
			return 0xD61F0000u | (Reg(Need(list, 1)[0]).Num << 5);
		case "blr":
			return 0xD63F0000u | (Reg(Need(list, 1)[0]).Num << 5);
		case "svc":
			return 0xD4000001u | (Imm16(Need(list, 1)[0]) << 5);
		case "brk":
			return 0xD4200000u | (Imm16(Need(list, 1)[0]) << 5);
		case "b":
			return 0x14000000 | Offset(Need(list, 1)[0], pc, 26, 0);
		case "bl":
			return 0x94000000u | Offset(Need(list, 1)[0], pc, 26, 0);
		default:
			{
				if (!text2.StartsWith("b.", StringComparison.Ordinal))
				{
					if (text2 != null)
					{
						int length = text2.Length;
						if (length == 3)
						{
							switch (text2[0])
							{
							case 'c':
								break;
							case 't':
								goto IL_0297;
							case 'm':
								goto IL_02ad;
							case 'a':
								goto IL_02c3;
							case 's':
								goto IL_02fb;
							case 'o':
								goto IL_0333;
							case 'e':
								goto IL_0349;
							case 'l':
								goto IL_035f;
							default:
								goto IL_0b55;
							}
							switch (text2)
							{
							case "cbz":
								break;
							case "cmp":
							case "cmn":
								goto IL_09d2;
							default:
								goto IL_0b55;
							}
							goto IL_05da;
						}
						if (length == 4)
						{
							char c = text2[3];
							if ((uint)c <= 107u)
							{
								if (c != 'b')
								{
									if (c != 'h')
									{
										if (c == 'k' && text2 == "movk")
										{
											goto IL_06ab;
										}
									}
									else if (text2 == "ldrh" || text2 == "strh")
									{
										goto IL_0b26;
									}
								}
								else if (text2 == "ldrb" || text2 == "strb")
								{
									goto IL_0b26;
								}
							}
							else if ((uint)c <= 112u)
							{
								if (c != 'n')
								{
									if (c == 'p' && text2 == "adrp")
									{
										goto IL_086d;
									}
								}
								else if (text2 == "movn")
								{
									goto IL_06ab;
								}
							}
							else
							{
								if (c == 's')
								{
									switch (text2)
									{
									case "adds":
									case "subs":
										break;
									case "ands":
										goto IL_0a8c;
									default:
										goto IL_0b55;
									}
									goto IL_090b;
								}
								if (c == 'z')
								{
									switch (text2)
									{
									case "cbnz":
										break;
									case "tbnz":
										goto IL_0633;
									case "movz":
										goto IL_06ab;
									default:
										goto IL_0b55;
									}
									goto IL_05da;
								}
							}
						}
					}
					goto IL_0b55;
				}
				int num2 = Array.IndexOf(Conditions, text2.Substring(2));
				if (num2 < 0)
				{
					throw new AsmException("unknown condition '" + text2.Substring(2) + "'");
				}
				return 0x54000000 | Offset(Need(list, 1)[0], pc, 19, 5) | (uint)num2;
			}
			IL_02ad:
			if (!(text2 == "mov"))
			{
				goto IL_0b55;
			}
			num3 = 2;
			goto IL_06b1;
			IL_0333:
			if (text2 == "orr")
			{
				goto IL_0a8c;
			}
			goto IL_0b55;
			IL_02fb:
			switch (text2)
			{
			case "sub":
				break;
			case "str":
				goto IL_0b26;
			case "stp":
				goto IL_0b34;
			default:
				goto IL_0b55;
			}
			goto IL_090b;
			IL_0349:
			if (text2 == "eor")
			{
				goto IL_0a8c;
			}
			goto IL_0b55;
			IL_0b34:
			return LoadStorePair(text, Need(list, 3), (list.Count > 3) ? list[3] : null);
			IL_06b1:
			if (list.Count >= 2 && IsImm(list[1]))
			{
				goto IL_06d6;
			}
			if (num3 != 1)
			{
				if (num3 != 2)
				{
					goto IL_06d6;
				}
				if (list.Count == 2)
				{
					Register rd = Reg(list[0]);
					Register register = Reg(list[1]);
					if (rd.IsSp || register.IsSp)
					{
						return AddSubImm(rd, register, 0L, 0, sub: false, setFlags: false);
					}
					return LogicalReg(704643072u, rd, new Register(31u, rd.Wide, IsSp: false), register, null);
				}
			}
			goto IL_0b55;
			IL_0b26:
			return LoadStore(text, Need(list, 2));
			IL_0a8c:
			Need(list, 3);
			rd2 = Reg(list[0]);
			rn = Reg(list[1]);
			return LogicalReg(text switch
			{
				"and" => 167772160u, 
				"orr" => 704643072u, 
				"eor" => 1241513984u, 
				_ => 1778384896u, 
			}, rd2, rn, Reg(list[2]), (list.Count > 3) ? list[3] : null);
			IL_06d6:
			register2 = Reg(list[0]);
			num4 = ParseImm(list[1]);
			num5 = 0;
			if (list.Count > 2)
			{
				num5 = ParseShiftAmount(list[2], "lsl");
			}
			text3 = text;
			if (text3 == "mov")
			{
				(text3, num4, num5) = FitMovImmediate((ulong)(register2.Wide ? num4 : ((uint)num4)), register2.Wide);
			}
			if ((num4 < 0 || num4 > 65535) ? true : false)
			{
				throw new AsmException("immediate must fit in 16 bits");
			}
			if (num5 % 16 != 0 || num5 > (register2.Wide ? 48 : 16))
			{
				throw new AsmException("bad shift");
			}
			num6 = ((text3 == "movz") ? 1384120320u : ((!(text3 == "movk")) ? 310378496u : 1920991232u));
			return num6 | (uint)(register2.Wide ? int.MinValue : 0) | (uint)(num5 / 16 << 21) | (uint)((int)num4 << 5) | register2.Num;
			IL_05da:
			register3 = Reg(Need(list, 2)[0]);
			return (uint)(((text == "cbz") ? 872415232 : 889192448) | (register3.Wide ? int.MinValue : 0)) | Offset(list[1], pc, 19, 5) | register3.Num;
			IL_090b:
			flag = text.StartsWith("sub");
			setFlags = text.EndsWith('s');
			Need(list, 3);
			rd3 = Reg(list[0]);
			rn2 = Reg(list[1]);
			if (IsImm(list[2]))
			{
				long num7 = ParseImm(list[2]);
				int shift = ((list.Count > 3) ? ParseShiftAmount(list[3], "lsl") : 0);
				if (num7 < 0)
				{
					num7 = -num7;
					flag = !flag;
				}
				return AddSubImm(rd3, rn2, num7, shift, flag, setFlags);
			}
			return AddSubReg(rd3, rn2, Reg(list[2]), (list.Count > 3) ? list[3] : null, flag, setFlags);
			IL_02c3:
			switch (text2)
			{
			case "adr":
				break;
			case "add":
				goto IL_090b;
			case "and":
				goto IL_0a8c;
			default:
				goto IL_0b55;
			}
			goto IL_086d;
			IL_0b55:
			throw new AsmException("unsupported instruction '" + text + "'");
			IL_0633:
			register4 = Reg(Need(list, 3)[0]);
			num8 = (uint)ParseImm(list[1]);
			if (num8 > 63)
			{
				throw new AsmException("bit number out of range");
			}
			return (uint)((text == "tbz") ? 905969664 : 922746880) | (num8 >> 5 << 31) | ((num8 & 0x1F) << 19) | Offset(list[2], pc, 14, 5) | register4.Num;
			IL_09d2:
			Need(list, 2);
			rn3 = Reg(list[0]);
			rd4 = new Register(31u, rn3.Wide, IsSp: false);
			flag2 = text == "cmp";
			if (IsImm(list[1]))
			{
				long num9 = ParseImm(list[1]);
				if (num9 < 0)
				{
					num9 = -num9;
					flag2 = !flag2;
				}
				return AddSubImm(rd4, rn3, num9, (list.Count > 2) ? ParseShiftAmount(list[2], "lsl") : 0, flag2, setFlags: true);
			}
			return AddSubReg(rd4, rn3, Reg(list[1]), (list.Count > 2) ? list[2] : null, flag2, setFlags: true);
			IL_086d:
			register5 = Reg(Need(list, 2)[0]);
			num10 = ParseImm(list[1]);
			num11 = ((!(text == "adrp")) ? (num10 - (long)pc) : ((num10 >> 12) - ((long)pc >> 12)));
			if (num11 < -1048576 || num11 >= 1048576)
			{
				throw new AsmException("target out of range");
			}
			num12 = (uint)((int)num11 & 0x1FFFFF);
			return (uint)((text == "adrp") ? (-1879048192) : 268435456) | ((num12 & 3) << 29) | (num12 >> 2 << 5) | register5.Num;
			IL_06ab:
			num3 = 1;
			goto IL_06b1;
			IL_0297:
			if (text2 == "tbz")
			{
				goto IL_0633;
			}
			goto IL_0b55;
			IL_035f:
			if (text2 == "ldr")
			{
				goto IL_0b26;
			}
			if (text2 == "ldp")
			{
				goto IL_0b34;
			}
			goto IL_0b55;
		}
	}

	private static uint AddSubImm(Register rd, Register rn, long imm, int shift, bool sub, bool setFlags)
	{
		if ((shift != 0 && shift != 12) || 1 == 0)
		{
			throw new AsmException("shift must be 0 or 12");
		}
		if (imm < 0 || imm > 4095)
		{
			throw new AsmException("immediate must be 0..4095");
		}
		return (uint)((sub ? 1073741824 : 0) | (setFlags ? 536870912 : 0) | 0x11000000 | (rd.Wide ? int.MinValue : 0) | ((shift == 12) ? 4194304 : 0) | ((int)imm << 10)) | (rn.Num << 5) | rd.Num;
	}

	private static uint AddSubReg(Register rd, Register rn, Register rm, string? shift, bool sub, bool setFlags)
	{
		int num = (sub ? 1073741824 : 0) | (setFlags ? 536870912 : 0) | 0xB000000 | (rd.Wide ? int.MinValue : 0);
		var (num2, num3) = ParseShift(shift);
		return (uint)num | (num2 << 22) | (rm.Num << 16) | (num3 << 10) | (rn.Num << 5) | rd.Num;
	}

	private static uint LogicalReg(uint opc, Register rd, Register rn, Register rm, string? shift)
	{
		var (num, num2) = ParseShift(shift);
		return opc | (uint)(rd.Wide ? int.MinValue : 0) | (num << 22) | (rm.Num << 16) | (num2 << 10) | (rn.Num << 5) | rd.Num;
	}

	private static uint LoadStore(string mnem, List<string> ops)
	{
		Register register = Reg(ops[0]);
		var (num, num2) = mnem switch
		{
			"ldr" => (register.Wide ? 4181721088u : 3107979264u, register.Wide ? 8 : 4), 
			"str" => (register.Wide ? 4177526784u : 3103784960u, register.Wide ? 8 : 4), 
			"ldrb" => (960495616u, 1), 
			"strb" => (956301312u, 1), 
			"ldrh" => (2034237440u, 2), 
			_ => (2030043136u, 2), 
		};
		var (register2, num3) = ParseMemory(ops[1]);
		if (num3 < 0 || num3 % num2 != 0L || num3 / num2 > 4095)
		{
			throw new AsmException($"offset must be 0..{4095 * num2} and a multiple of {num2}");
		}
		return num | (uint)((int)(num3 / num2) << 10) | (register2.Num << 5) | register.Num;
	}

	private static uint LoadStorePair(string mnem, List<string> ops, string? postImm)
	{
		Register register = Reg(ops[0]);
		Register register2 = Reg(ops[1]);
		if (register.Wide != register2.Wide)
		{
			throw new AsmException("register widths differ");
		}
		bool flag = ops[2].EndsWith('!');
		(Register Base, long Offset) tuple = ParseMemory(ops[2].TrimEnd('!'));
		Register item = tuple.Base;
		long num = tuple.Offset;
		bool flag2 = false;
		if (postImm != null)
		{
			num = ParseImm(postImm);
			flag2 = true;
		}
		int num2 = (register.Wide ? 8 : 4);
		if (num % num2 != 0L || num / num2 < -64 || num / num2 > 63)
		{
			throw new AsmException($"offset must be a multiple of {num2} in range");
		}
		uint num3 = (flag2 ? 8388608u : (flag ? 25165824u : 16777216u));
		uint num4 = ((mnem == "ldp") ? 4194304u : 0u);
		return (uint)(register.Wide ? (-1476395008) : 671088640) | num3 | num4 | (uint)(((int)(num / num2) & 0x7F) << 15) | (register2.Num << 10) | (item.Num << 5) | register.Num;
	}

	private static Register Reg(string s)
	{
		s = s.Trim().ToLowerInvariant();
		switch (s)
		{
		case "sp":
			return new Register(31u, Wide: true, IsSp: true);
		case "wsp":
			return new Register(31u, Wide: false, IsSp: true);
		case "xzr":
			return new Register(31u, Wide: true, IsSp: false);
		case "wzr":
			return new Register(31u, Wide: false, IsSp: false);
		case "lr":
			return new Register(30u, Wide: true, IsSp: false);
		case "fp":
			return new Register(29u, Wide: true, IsSp: false);
		default:
		{
			bool flag = s.Length >= 2;
			if (flag)
			{
				char c = s[0];
				bool flag2 = ((c == 'w' || c == 'x') ? true : false);
				flag = flag2;
			}
			if (flag && uint.TryParse(s.AsSpan(1), out var result) && result <= 30)
			{
				return new Register(result, s[0] == 'x', IsSp: false);
			}
			throw new AsmException("expected a register, got '" + s + "'");
		}
		}
	}

	private static bool IsImm(string s)
	{
		if (!s.TrimStart().StartsWith('#'))
		{
			if (s.Length > 0)
			{
				if (!char.IsDigit(s.Trim()[0]))
				{
					return s.Trim()[0] == '-';
				}
				return true;
			}
			return false;
		}
		return true;
	}

	private static long ParseImm(string s)
	{
		s = s.Trim().TrimStart('#');
		bool num = s.StartsWith('-');
		if (num)
		{
			s = s.Substring(1);
		}
		long result2;
		if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			if (!ulong.TryParse(s.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
			{
				throw new AsmException("bad number '" + s + "'");
			}
			result2 = (long)result;
		}
		else if (!long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out result2))
		{
			throw new AsmException("bad number '" + s + "'");
		}
		if (!num)
		{
			return result2;
		}
		return -result2;
	}

	private static uint Imm16(string s)
	{
		long num = ParseImm(s);
		if ((num < 0 || num > 65535) ? true : false)
		{
			throw new AsmException("immediate must fit in 16 bits");
		}
		return (uint)num;
	}

	private static int ParseShiftAmount(string s, string kind)
	{
		s = s.Trim().ToLowerInvariant();
		if (!s.StartsWith(kind))
		{
			throw new AsmException("expected '" + kind + " #n'");
		}
		return (int)ParseImm(s.Substring(kind.Length));
	}

	private static (uint Type, uint Amount) ParseShift(string? s)
	{
		if (s == null)
		{
			return (Type: 0u, Amount: 0u);
		}
		s = s.Trim().ToLowerInvariant();
		int item;
		if (!s.StartsWith("lsl"))
		{
			if (!s.StartsWith("lsr"))
			{
				if (!s.StartsWith("asr"))
				{
					throw new AsmException("unsupported shift '" + s + "'");
				}
				item = 2;
			}
			else
			{
				item = 1;
			}
		}
		else
		{
			item = 0;
		}
		long num = ParseImm(s.Substring(3));
		if ((num < 0 || num > 63) ? true : false)
		{
			throw new AsmException("shift amount out of range");
		}
		return (Type: (uint)item, Amount: (uint)num);
	}

	private static (Register Base, long Offset) ParseMemory(string s)
	{
		s = s.Trim();
		if (!s.StartsWith('[') || !s.EndsWith(']'))
		{
			throw new AsmException("expected [base, #offset], got '" + s + "'");
		}
		string text = s;
		string[] array = text.Substring(1, text.Length - 1 - 1).Split(',', StringSplitOptions.TrimEntries);
		Register item = Reg(array[0]);
		if (!item.Wide && !item.IsSp)
		{
			throw new AsmException("base register must be 64-bit");
		}
		return (Base: item, Offset: (array.Length > 1) ? ParseImm(array[1]) : 0);
	}

	private static uint Offset(string target, ulong pc, int bits, int shift)
	{
		long num = ParseImm(target) - (long)pc;
		if (num % 4 != 0L)
		{
			throw new AsmException("branch target must be 4-byte aligned");
		}
		num /= 4;
		long num2 = 1L << bits - 1;
		if (num < -num2 || num >= num2)
		{
			throw new AsmException("branch target out of range");
		}
		return (uint)(((int)num & (int)((1L << bits) - 1)) << shift);
	}

	private static (string Op, long Imm, int Shift) FitMovImmediate(ulong value, bool wide)
	{
		int num = (wide ? 4 : 2);
		for (int i = 0; i < num; i++)
		{
			if ((value & (ulong)(~(65535L << i * 16))) == 0L)
			{
				return (Op: "movz", Imm: (long)((value >> i * 16) & 0xFFFF), Shift: i * 16);
			}
		}
		ulong num2 = (wide ? (~value) : (~value & 0xFFFFFFFFu));
		for (int j = 0; j < num; j++)
		{
			if ((num2 & (ulong)(~(65535L << j * 16))) == 0L)
			{
				return (Op: "movn", Imm: (long)((num2 >> j * 16) & 0xFFFF), Shift: j * 16);
			}
		}
		throw new AsmException("immediate cannot be encoded with a single mov; use movz/movk");
	}

	private static List<string> Need(List<string> ops, int count)
	{
		if (ops.Count < count)
		{
			throw new AsmException($"expected {count} operand(s)");
		}
		return ops;
	}

	private static List<string> SplitOperands(string s)
	{
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		for (int i = 0; i < s.Length; i++)
		{
			if (s[i] == '[')
			{
				num++;
			}
			else if (s[i] == ']')
			{
				num--;
			}
			else if (s[i] == ',' && num == 0)
			{
				int num3 = num2;
				list.Add(s.Substring(num3, i - num3).Trim());
				num2 = i + 1;
			}
		}
		if (num2 < s.Length)
		{
			list.Add(s.Substring(num2).Trim());
		}
		return list;
	}
}
