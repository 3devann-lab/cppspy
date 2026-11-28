using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Decompiler;

public static class PseudoC
{
	private sealed class Generator
	{
		private readonly BinaryImage _image;

		private readonly Function _fn;

		private readonly StringBuilder _sb = new StringBuilder();

		private readonly HashSet<ulong> _labels = new HashSet<ulong>();

		private readonly HashSet<int> _writtenRegs = new HashSet<int>();

		private (string Lhs, string Rhs, string Signed, string Unsigned)? _flags;

		private readonly HashSet<int> _assignedSinceCall = new HashSet<int>();

		private int _unlifted;

		private int _elided;

		public Generator(BinaryImage image, Function fn)
		{
			_image = image;
			_fn = fn;
		}

		public string Run()
		{
			foreach (Instruction instruction in _fn.Instructions)
			{
				uint w = Word(instruction);
				ulong? num = A64.BranchTarget(instruction.Addr, w);
				if (num.HasValue)
				{
					ulong valueOrDefault = num.GetValueOrDefault();
					if (!A64.IsBl(w) && _fn.Contains(valueOrDefault))
					{
						_labels.Add(valueOrDefault);
					}
				}
			}
			int paramCount = 0;
			HashSet<int> hashSet = new HashSet<int>();
			bool flag = false;
			bool flag2 = false;
			foreach (Instruction instruction2 in _fn.Instructions)
			{
				var (list, list2) = RegUse(instruction2);
				foreach (int item in list)
				{
					if (item < 8 && !hashSet.Contains(item))
					{
						paramCount = Math.Max(paramCount, item + 1);
					}
				}
				foreach (var (num2, flag3) in list2)
				{
					hashSet.Add(num2);
					if (num2 == 0)
					{
						if (flag3)
						{
							flag = true;
						}
						else
						{
							flag2 = true;
						}
					}
				}
			}
			string text = (flag ? "uint64_t" : (flag2 ? "uint32_t" : "void"));
			StringBuilder stringBuilder = new StringBuilder();
			StringBuilder stringBuilder2;
			StringBuilder.AppendInterpolatedStringHandler handler;
			foreach (Instruction instruction3 in _fn.Instructions)
			{
				if (_labels.Contains(instruction3.Addr))
				{
					stringBuilder2 = stringBuilder;
					StringBuilder stringBuilder3 = stringBuilder2;
					handler = new StringBuilder.AppendInterpolatedStringHandler(5, 1, stringBuilder2);
					handler.AppendLiteral("loc_");
					handler.AppendFormatted(instruction3.Addr, "X");
					handler.AppendLiteral(":");
					stringBuilder3.AppendLine(ref handler);
					_flags = null;
				}
				foreach (string item2 in Lift(instruction3, text))
				{
					stringBuilder.AppendLine("    " + item2);
				}
			}
			List<string> list3 = (from r in _writtenRegs
				where r >= paramCount
				orderby r
				select $"x{r}").ToList();
			_sb.AppendLine("// Best-effort pseudocode: unstructured, argument counts and types are guesses. Verify against the disassembly.");
			string note = _fn.Note;
			if (note != null)
			{
				stringBuilder2 = _sb;
				StringBuilder stringBuilder4 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
				handler.AppendLiteral("// ");
				handler.AppendFormatted(note);
				stringBuilder4.AppendLine(ref handler);
			}
			string demangled = _fn.Demangled;
			if (demangled != null)
			{
				stringBuilder2 = _sb;
				StringBuilder stringBuilder5 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(3, 1, stringBuilder2);
				handler.AppendLiteral("// ");
				handler.AppendFormatted(demangled);
				stringBuilder5.AppendLine(ref handler);
			}
			if (_elided > 0)
			{
				stringBuilder2 = _sb;
				StringBuilder stringBuilder6 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(46, 1, stringBuilder2);
				handler.AppendLiteral("// ");
				handler.AppendFormatted(_elided);
				handler.AppendLiteral(" frame setup/teardown instruction(s) elided");
				stringBuilder6.AppendLine(ref handler);
			}
			if (_unlifted > 0)
			{
				stringBuilder2 = _sb;
				StringBuilder stringBuilder7 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(67, 1, stringBuilder2);
				handler.AppendLiteral("// ");
				handler.AppendFormatted(_unlifted);
				handler.AppendLiteral(" instruction(s) could not be lifted and are kept as asm comments");
				stringBuilder7.AppendLine(ref handler);
			}
			string text2 = string.Join(", ", from r in Enumerable.Range(0, paramCount)
				select $"uint64_t x{r}");
			stringBuilder2 = _sb;
			StringBuilder stringBuilder8 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(3, 3, stringBuilder2);
			handler.AppendFormatted(text);
			handler.AppendLiteral(" ");
			handler.AppendFormatted(_fn.UserName ?? _fn.Name);
			handler.AppendLiteral("(");
			handler.AppendFormatted((text2.Length == 0) ? "void" : text2);
			handler.AppendLiteral(")");
			stringBuilder8.AppendLine(ref handler);
			_sb.AppendLine("{");
			if (list3.Count > 0)
			{
				stringBuilder2 = _sb;
				StringBuilder stringBuilder9 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(14, 1, stringBuilder2);
				handler.AppendLiteral("    uint64_t ");
				handler.AppendFormatted(string.Join(", ", list3));
				handler.AppendLiteral(";");
				stringBuilder9.AppendLine(ref handler);
			}
			_sb.Append(stringBuilder);
			_sb.AppendLine("}");
			return _sb.ToString();
		}

		private List<string> Lift(Instruction insn, string retType)
		{
			string m = insn.Mnemonic;
			List<string> list = Split(insn.OpStr);
			string note = DataNote(insn.Addr);
			Word(insn);
			switch (m)
			{
			case "nop":
			case "bti":
			case "autiasp":
			case "paciasp":
			case "hint":
				return Skip();
			case "ret":
				return new List<string> { (retType == "void") ? "return;" : "return x0;" };
			case "b":
				if (list.Count == 1)
				{
					ulong? num = Target(list[0]);
					if (num.HasValue)
					{
						ulong valueOrDefault = num.GetValueOrDefault();
						return new List<string> { _fn.Contains(valueOrDefault) ? $"goto loc_{valueOrDefault:X};" : $"return {CalleeName(valueOrDefault)}({Args()});" };
					}
				}
				break;
			case "br":
				if (list.Count == 1)
				{
					return new List<string> { "goto *" + ReadReg(list[0], exact: true) + "; /* indirect jump */" };
				}
				break;
			case "bl":
				if (list.Count == 1)
				{
					ulong? num = Target(list[0]);
					if (num.HasValue)
					{
						ulong valueOrDefault2 = num.GetValueOrDefault();
						string text2 = CalleeName(valueOrDefault2) + "(" + Args() + ")";
						_assignedSinceCall.Clear();
						_writtenRegs.Add(0);
						_flags = null;
						return One("x0 = " + text2 + ";");
					}
				}
				break;
			case "blr":
				if (list.Count == 1)
				{
					string text = $"((uint64_t (*)(void)){ReadReg(list[0], exact: true)})({Args()})";
					_assignedSinceCall.Clear();
					_writtenRegs.Add(0);
					_flags = null;
					return One("x0 = " + text + ";");
				}
				break;
			case "svc":
				return new List<string> { "syscall(" + list.ElementAtOrDefault(0)?.TrimStart('#') + "); /* svc */" };
			}
			if (IsFrameInsn(m, list))
			{
				return Skip();
			}
			string text3 = m;
			if (text3 != null)
			{
				int length = text3.Length;
				if (length != 3)
				{
					if (length == 4)
					{
						switch (text3[3])
						{
						case 'z':
							break;
						case 'n':
							if (!(text3 == "movn") || list.Count != 2)
							{
								goto IL_10dd;
							}
							return Assign(list[0], "~" + Operand(list[1], exact: false), isConst: true, One);
						case 'k':
						{
							if (!(text3 == "movk") || list.Count < 2)
							{
								goto IL_10dd;
							}
							int value = ((list.Count > 2) ? ParseShift(list[2]) : 0);
							string value2 = RegName(list[0]);
							NoteWrite(list[0]);
							return One($"{value2} = ({value2} & ~(0xFFFFull << {value})) | ({Operand(list[1], exact: false)} << {value});");
						}
						case 'p':
							goto IL_0747;
						case 'v':
							goto IL_075d;
						case 's':
							goto IL_0784;
						case 't':
							goto IL_079a;
						case 'l':
							goto IL_07b0;
						default:
							goto IL_10dd;
						}
						switch (text3)
						{
						case "movz":
							break;
						case "cbnz":
							goto IL_0f36;
						case "tbnz":
							goto IL_0ff9;
						default:
							goto IL_10dd;
						}
						goto IL_07c6;
					}
				}
				else
				{
					switch (text3[2])
					{
					case 'v':
						break;
					case 'n':
						if (!(text3 == "mvn") || list.Count != 2)
						{
							goto IL_10dd;
						}
						return Assign(list[0], "~" + Operand(list[1], exact: false), isConst: false, One);
					case 'r':
						switch (text3)
						{
						case "adr":
							break;
						case "orr":
						case "eor":
							goto IL_09c0;
						case "lsr":
						case "asr":
							goto IL_0b0b;
						default:
							goto IL_10dd;
						}
						goto IL_094e;
					case 'g':
						if (!(text3 == "neg") || list.Count != 2)
						{
							goto IL_10dd;
						}
						return Assign(list[0], "-" + Operand(list[1], exact: false), isConst: false, One);
					case 'd':
						if (text3 == "add" || text3 == "and")
						{
							goto IL_09c0;
						}
						goto IL_10dd;
					case 'b':
						if (text3 == "sub")
						{
							goto IL_09c0;
						}
						goto IL_10dd;
					case 'l':
						if (text3 == "mul" || text3 == "lsl")
						{
							goto IL_09c0;
						}
						goto IL_10dd;
					case 'p':
						if (!(text3 == "cmp") || list.Count < 2)
						{
							goto IL_10dd;
						}
						SetFlags(list[0], Operand(list[0], exact: true), Operand(list[1], exact: true));
						return new List<string> { "/* cmp " + insn.OpStr + " */" };
					case 't':
						if (!(text3 == "tst") || list.Count != 2)
						{
							goto IL_10dd;
						}
						_flags = ($"({Operand(list[0], exact: true)} & {Operand(list[1], exact: true)})", "0", "int64_t", "uint64_t");
						return new List<string> { "/* tst " + insn.OpStr + " */" };
					case 'z':
						goto IL_06bc;
					default:
						goto IL_10dd;
						IL_09c0:
						if (list.Count >= 3)
						{
							goto IL_09cc;
						}
						goto IL_10dd;
					}
					if (text3 == "mov")
					{
						goto IL_07c6;
					}
				}
			}
			goto IL_10dd;
			IL_09cc:
			string value3 = m switch
			{
				"add" => "+", 
				"sub" => "-", 
				"mul" => "*", 
				"and" => "&", 
				"orr" => "|", 
				"eor" => "^", 
				_ => "<<", 
			};
			string text4 = Operand(list[2], exact: false);
			if (list.Count > 3)
			{
				text4 = Shifted(text4, list[3]);
			}
			if (text4 == null)
			{
				return Asm();
			}
			string rhs = $"{Operand(list[1], exact: false)} {value3} {text4}";
			return Assign(list[0], rhs, isConst: false, One);
			IL_06bc:
			if (text3 == "cbz")
			{
				goto IL_0f36;
			}
			if (text3 == "tbz")
			{
				goto IL_0ff9;
			}
			goto IL_10dd;
			IL_07b0:
			if (!(text3 == "csel") || list.Count != 4)
			{
				goto IL_10dd;
			}
			string text5 = Cond(list[3]);
			if (text5 == null)
			{
				return Asm();
			}
			return Assign(list[0], $"({text5}) ? {Operand(list[1], exact: false)} : {Operand(list[2], exact: false)}", isConst: false, One);
			IL_0ff9:
			if (list.Count == 3)
			{
				ulong? num = Target(list[2]);
				if (num.HasValue)
				{
					ulong valueOrDefault3 = num.GetValueOrDefault();
					return new List<string> { $"if ({((m == "tbz") ? "!" : "")}({Operand(list[0], exact: true)} & (1ull << {list[1].TrimStart('#')}))) goto loc_{valueOrDefault3:X};" };
				}
			}
			goto IL_10dd;
			IL_0b0b:
			if (list.Count == 3)
			{
				string text6 = m;
				bool flag = ((text6 == "lsr" || text6 == "asr") ? true : false);
				string value4 = (flag ? ">>" : "/");
				text6 = m;
				flag = ((text6 == "asr" || text6 == "sdiv") ? true : false);
				string value5 = ((!flag) ? "" : (IsWide(list[0]) ? "(int64_t)" : "(int32_t)"));
				return Assign(list[0], $"{value5}{Operand(list[1], exact: true)} {value4} {Operand(list[2], exact: true)}", isConst: false, One);
			}
			goto IL_10dd;
			IL_07c6:
			if (list.Count == 2)
			{
				return Assign(list[0], Operand(list[1], exact: false), IsImm(list[1]), One);
			}
			goto IL_10dd;
			IL_094e:
			if (list.Count == 2)
			{
				return Assign(list[0], Operand(list[1], exact: false), isConst: true, One);
			}
			goto IL_10dd;
			IL_0747:
			if (text3 == "adrp")
			{
				goto IL_094e;
			}
			goto IL_10dd;
			IL_0f36:
			if (list.Count == 2)
			{
				ulong? num = Target(list[1]);
				if (num.HasValue)
				{
					ulong valueOrDefault4 = num.GetValueOrDefault();
					return new List<string> { $"if ({Operand(list[0], exact: true)} {((m == "cbz") ? "==" : "!=")} 0) goto loc_{valueOrDefault4:X};" };
				}
			}
			goto IL_10dd;
			IL_079a:
			if (!(text3 == "cset") || list.Count != 2)
			{
				goto IL_10dd;
			}
			string text7 = Cond(list[1]);
			if (text7 == null)
			{
				return Asm();
			}
			return Assign(list[0], "(" + text7 + ")", isConst: false, One);
			IL_10dd:
			if (text3.StartsWith("b.", StringComparison.Ordinal) && list.Count == 1)
			{
				ulong? num = Target(list[0]);
				if (num.HasValue)
				{
					ulong valueOrDefault5 = num.GetValueOrDefault();
					string text8 = Cond(text3.Substring(2));
					if (text8 == null)
					{
						return new List<string> { $"if (/* flags: {text3.Substring(2)} */) goto loc_{valueOrDefault5:X};" };
					}
					return new List<string> { $"if ({text8}) goto loc_{valueOrDefault5:X};" };
				}
			}
			if (TryMemory(m, list, out List<string> result))
			{
				return result;
			}
			return Asm();
			IL_0784:
			if (text3 == "subs")
			{
				if (list.Count == 3 && IsZeroReg(list[0]))
				{
					SetFlags(list[1], Operand(list[1], exact: true), Operand(list[2], exact: true));
					return new List<string> { $"/* cmp {list[1]}, {list[2]} */" };
				}
				if (list.Count == 3)
				{
					SetFlags(list[0], Operand(list[1], exact: true), Operand(list[2], exact: true));
					return Assign(list[0], Operand(list[1], exact: false) + " - " + Operand(list[2], exact: false), isConst: false, One);
				}
			}
			goto IL_10dd;
			IL_075d:
			if (text3 == "sdiv" || text3 == "udiv")
			{
				goto IL_0b0b;
			}
			goto IL_10dd;
			List<string> Asm()
			{
				_unlifted++;
				return new List<string> { $"/* asm: {m} {insn.OpStr} */" };
			}
			List<string> One(string s)
			{
				return new List<string> { (note == null) ? s : (s + " // -> " + note) };
			}
			List<string> Skip()
			{
				_elided++;
				return new List<string>();
			}
		}

		private bool TryMemory(string m, List<string> ops, out List<string> result)
		{
			result = new List<string>();
			bool flag = m.StartsWith("ldr", StringComparison.Ordinal) || m.StartsWith("ldur", StringComparison.Ordinal);
			bool flag2 = m.StartsWith("str", StringComparison.Ordinal) || m.StartsWith("stur", StringComparison.Ordinal);
			bool flag3 = m == "ldp";
			bool flag4 = m == "stp";
			if (!(flag || flag2 || flag3 || flag4))
			{
				return false;
			}
			if (flag || flag2)
			{
				if (ops.Count < 2 || !IsGpr(ops[0]))
				{
					_unlifted++;
					result.Add($"/* asm: {m} {string.Join(", ", ops)} */");
					return true;
				}
				(string? Expr, string? Before, string? After) tuple = Address(ops[1], (ops.Count > 2) ? ops[2] : null);
				string item = tuple.Expr;
				string item2 = tuple.Before;
				string item3 = tuple.After;
				string text = Type(ops[0]);
				if (text == null || item == null)
				{
					_unlifted++;
					result.Add($"/* asm: {m} {string.Join(", ", ops)} */");
					return true;
				}
				string text2 = $"*({text} *)({item})";
				if (item2 != null)
				{
					result.Add(item2);
				}
				if (flag)
				{
					result.AddRange(Assign(ops[0], text2, isConst: false, (string s) => new List<string> { s }));
				}
				else
				{
					result.Add(text2 + " = " + Operand(ops[0], exact: false) + ";");
				}
				if (item3 != null)
				{
					result.Add(item3);
				}
				return true;
			}
			if (ops.Count < 3 || !IsGpr(ops[0]) || !IsGpr(ops[1]))
			{
				_unlifted++;
				result.Add($"/* asm: {m} {string.Join(", ", ops)} */");
				return true;
			}
			(string? Expr, string? Before, string? After) tuple2 = Address(ops[2], (ops.Count > 3) ? ops[3] : null);
			string item4 = tuple2.Expr;
			string item5 = tuple2.Before;
			string item6 = tuple2.After;
			string text3 = Type(ops[0]);
			if (text3 == null || item4 == null)
			{
				_unlifted++;
				result.Add($"/* asm: {m} {string.Join(", ", ops)} */");
				return true;
			}
			if (item5 != null)
			{
				result.Add(item5);
			}
			int value = ((text3 == "uint64_t") ? 8 : 4);
			string text4 = $"*({text3} *)({item4})";
			string text5 = $"*({text3} *)({item4} + {value})";
			if (flag3)
			{
				result.AddRange(Assign(ops[0], text4, isConst: false, (string s) => new List<string> { s }));
				result.AddRange(Assign(ops[1], text5, isConst: false, (string s) => new List<string> { s }));
			}
			else
			{
				result.Add(text4 + " = " + Operand(ops[0], exact: false) + ";");
				result.Add(text5 + " = " + Operand(ops[1], exact: false) + ";");
			}
			if (item6 != null)
			{
				result.Add(item6);
			}
			return true;
			string? Type(string reg)
			{
				string text6 = m;
				if (text6 != null)
				{
					int length = text6.Length;
					if (length != 4)
					{
						if (length == 5)
						{
							char c = text6[4];
							if (c == 'b')
							{
								switch (text6)
								{
								case "ldurb":
								case "sturb":
									break;
								case "ldrsb":
									return "int8_t";
								default:
									goto IL_0124;
								}
								goto IL_00fc;
							}
							if (c == 'h')
							{
								switch (text6)
								{
								case "ldurh":
								case "sturh":
									break;
								case "ldrsh":
									return "int16_t";
								default:
									goto IL_0124;
								}
								goto IL_0104;
							}
							if (c == 'w' && text6 == "ldrsw")
							{
								return "int32_t";
							}
						}
					}
					else
					{
						char c = text6[0];
						if (c != 'l')
						{
							if (c == 's')
							{
								if (text6 == "strb")
								{
									goto IL_00fc;
								}
								if (text6 == "strh")
								{
									goto IL_0104;
								}
							}
						}
						else
						{
							if (text6 == "ldrb")
							{
								goto IL_00fc;
							}
							if (text6 == "ldrh")
							{
								goto IL_0104;
							}
						}
					}
				}
				goto IL_0124;
				IL_00fc:
				return "uint8_t";
				IL_0124:
				return reg.StartsWith('x') ? "uint64_t" : (reg.StartsWith('w') ? "uint32_t" : null);
				IL_0104:
				return "uint16_t";
			}
		}

		private (string? Expr, string? Before, string? After) Address(string mem, string? postImm)
		{
			if (!mem.StartsWith('['))
			{
				return (Expr: null, Before: null, After: null);
			}
			bool num = mem.EndsWith('!');
			string[] array = mem.TrimEnd('!').TrimStart('[').TrimEnd(']')
				.Split(',', StringSplitOptions.TrimEntries);
			string text = ((array[0] == "sp") ? "sp" : RegName(array[0]));
			string item = text;
			string text2 = "0";
			if (array.Length > 1)
			{
				text2 = (array[1].StartsWith('#') ? array[1].Substring(1) : Operand(array[1], exact: false));
				if (array.Length > 2)
				{
					text2 = Shifted(text2, array[2]) ?? text2;
				}
			}
			string item2 = null;
			string item3 = null;
			if (num)
			{
				item2 = text + " += " + text2 + ";";
			}
			else if (!IsZero(text2))
			{
				item = text + " + " + text2;
			}
			if (postImm != null && postImm.StartsWith('#'))
			{
				item3 = text + " += " + postImm.Substring(1) + ";";
			}
			return (Expr: item, Before: item2, After: item3);
		}

		private List<string> Assign(string dest, string rhs, bool isConst, Func<string, List<string>> emit)
		{
			if (IsZeroReg(dest))
			{
				return new List<string>();
			}
			string text = RegName(dest);
			NoteWrite(dest);
			if (!IsWide(dest) && !isConst)
			{
				rhs = "(uint32_t)(" + rhs + ")";
			}
			if ((dest.StartsWith('w') || dest.StartsWith('x')) && int.TryParse(dest.AsSpan(1), out var result))
			{
				_assignedSinceCall.Add(result);
			}
			return emit(text + " = " + rhs + ";");
		}

		private void NoteWrite(string reg)
		{
			if ((reg.StartsWith('x') || reg.StartsWith('w')) && int.TryParse(reg.AsSpan(1), out var result))
			{
				_writtenRegs.Add(result);
			}
		}

		private void SetFlags(string leftReg, string lhs, string rhs)
		{
			bool flag = IsWide(leftReg);
			_flags = (lhs, rhs, flag ? "int64_t" : "int32_t", flag ? "uint64_t" : "uint32_t");
		}

		private string? Cond(string cc)
		{
			(string, string, string, string)? flags = _flags;
			(string Lhs, string Rhs, string Signed, string Unsigned) f;
			if (flags.HasValue)
			{
				f = flags.GetValueOrDefault();
				switch (cc)
				{
				case "eq":
					return Cmp("==", signed: true);
				case "ne":
					return Cmp("!=", signed: true);
				case "lt":
					return Cmp("<", signed: true);
				case "le":
					return Cmp("<=", signed: true);
				case "gt":
					return Cmp(">", signed: true);
				case "ge":
					return Cmp(">=", signed: true);
				case "lo":
				case "cc":
					return Cmp("<", signed: false);
				case "ls":
					return Cmp("<=", signed: false);
				case "hi":
					return Cmp(">", signed: false);
				case "hs":
				case "cs":
					return Cmp(">=", signed: false);
				default:
					return null;
				}
			}
			return null;
			string Cmp(string op, bool signed)
			{
				string value = (signed ? f.Signed : f.Unsigned);
				if ((op == "==" || op == "!=") ? true : false)
				{
					return $"{f.Lhs} {op} {f.Rhs}";
				}
				return $"({value}){f.Lhs} {op} ({value}){f.Rhs}";
			}
		}

		private string Args()
		{
			int i;
			for (i = 0; _assignedSinceCall.Contains(i) && i < 8; i++)
			{
			}
			return string.Join(", ", from r in Enumerable.Range(0, i)
				select $"x{r}");
		}

		private string CalleeName(ulong target)
		{
			Function function = _image.FunctionAt(target);
			if (function == null)
			{
				return $"sub_{target:X}";
			}
			string text = function.UserName ?? function.Name;
			if (function.IsPlt && text.EndsWith("@plt", StringComparison.Ordinal))
			{
				string text2 = text;
				text = text2.Substring(0, text2.Length - 4);
			}
			if (target != function.Addr)
			{
				return $"{text}_0x{target - function.Addr:X}";
			}
			return text;
		}

		private string? DataNote(ulong addr)
		{
			foreach (XRef item in _image.XRefs.From(addr))
			{
				if (item.Kind == XRefKind.Data)
				{
					string text = _image.Describe(item.Dst);
					if (text != null)
					{
						return text;
					}
				}
			}
			return null;
		}

		private static bool IsFrameInsn(string m, List<string> ops)
		{
			bool flag = ((m == "stp" || m == "ldp") ? true : false);
			if (flag && ops.Count >= 3 && ops[0] == "x29" && ops[1] == "x30" && ops[2].StartsWith("[sp"))
			{
				return true;
			}
			if (m == "mov" && ops.Count == 2 && ops[0] == "x29" && ops[1] == "sp")
			{
				return true;
			}
			if (m == "add" && ops.Count == 3 && ops[0] == "x29" && ops[1] == "sp")
			{
				return true;
			}
			flag = ((m == "sub" || m == "add") ? true : false);
			if (flag && ops.Count == 3 && ops[0] == "sp" && ops[1] == "sp")
			{
				return true;
			}
			return false;
		}

		private static (List<int> Reads, List<(int Reg, bool Wide)> Writes) RegUse(Instruction i)
		{
			List<int> list = new List<int>();
			List<(int, bool)> list2 = new List<(int, bool)>();
			List<string> list3 = Split(i.OpStr);
			string mnemonic = i.Mnemonic;
			if (mnemonic != null)
			{
				int length = mnemonic.Length;
				if (length != 3)
				{
					if (length == 4)
					{
						switch (mnemonic[3])
						{
						case 'z':
							break;
						case 'n':
							goto IL_01fa;
						case 'k':
							goto IL_020a;
						case 'v':
							goto IL_021a;
						case 't':
							goto IL_0238;
						case 'l':
							goto IL_0248;
						case 'p':
							goto IL_0258;
						default:
							goto IL_026b;
						}
						if (mnemonic == "movz")
						{
							goto IL_0266;
						}
					}
				}
				else
				{
					switch (mnemonic[1])
					{
					case 'o':
						break;
					case 'v':
						goto IL_010c;
					case 'd':
						goto IL_0122;
					case 'u':
						goto IL_0149;
					case 'n':
						goto IL_0170;
					case 'r':
						goto IL_0186;
					case 's':
						goto IL_019c;
					case 'e':
						goto IL_01d4;
					default:
						goto IL_026b;
					}
					if (mnemonic == "mov" || mnemonic == "eor")
					{
						goto IL_0266;
					}
				}
			}
			goto IL_026b;
			IL_01fa:
			if (mnemonic == "movn")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_021a:
			if (mnemonic == "sdiv" || mnemonic == "udiv")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_0258:
			if (mnemonic == "adrp")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_0266:
			bool flag = true;
			goto IL_026e;
			IL_010c:
			if (mnemonic == "mvn")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_0122:
			if (mnemonic == "add" || mnemonic == "adr")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_026e:
			bool flag2 = flag || i.Mnemonic.StartsWith("ldr", StringComparison.Ordinal);
			if (!flag2)
			{
				string mnemonic2 = i.Mnemonic;
				bool flag3 = ((mnemonic2 == "ldp" || mnemonic2 == "subs") ? true : false);
				flag2 = flag3;
			}
			bool flag4 = flag2;
			for (int j = 0; j < list3.Count; j++)
			{
				foreach (var (num, item) in RegsIn(list3[j]))
				{
					if (flag4 && (j == 0 || (i.Mnemonic == "ldp" && j == 1)) && !list3[j].StartsWith('['))
					{
						list2.Add((num, item));
					}
					else
					{
						list.Add(num);
					}
				}
			}
			mnemonic = i.Mnemonic;
			if ((mnemonic == "bl" || mnemonic == "blr") ? true : false)
			{
				list2.Add((0, true));
			}
			return (Reads: list, Writes: list2);
			IL_0149:
			if (mnemonic == "sub" || mnemonic == "mul")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_026b:
			flag = false;
			goto IL_026e;
			IL_0170:
			if (mnemonic == "and")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_0186:
			if (mnemonic == "orr")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_019c:
			switch (mnemonic)
			{
			case "lsl":
			case "lsr":
			case "asr":
				break;
			default:
				goto IL_026b;
			}
			goto IL_0266;
			IL_01d4:
			if (mnemonic == "neg")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_020a:
			if (mnemonic == "movk")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_0248:
			if (mnemonic == "csel")
			{
				goto IL_0266;
			}
			goto IL_026b;
			IL_0238:
			if (mnemonic == "cset")
			{
				goto IL_0266;
			}
			goto IL_026b;
		}

		private static IEnumerable<(int, bool)> RegsIn(string op)
		{
			string[] array = op.Split(new char[6] { ' ', ',', '[', ']', '!', '#' }, StringSplitOptions.RemoveEmptyEntries);
			foreach (string text in array)
			{
				if ((text[0] == 'x' || text[0] == 'w') && text.Length > 1 && text.Length <= 3 && int.TryParse(text.AsSpan(1), out var result) && result <= 30)
				{
					yield return (result, text[0] == 'x');
				}
			}
		}

		private static string RegName(string reg)
		{
			if ((!(reg == "sp") && !(reg == "wsp")) || 1 == 0)
			{
				if (!IsZeroReg(reg))
				{
					return "x" + reg.Substring(1);
				}
				return "0";
			}
			return "sp";
		}

		private static string ReadReg(string reg, bool exact)
		{
			if ((reg == "sp" || reg == "wsp") ? true : false)
			{
				return "sp";
			}
			if (IsZeroReg(reg))
			{
				return "0";
			}
			if (!(reg[0] == 'w' && exact))
			{
				return "x" + reg.Substring(1);
			}
			return "(uint32_t)x" + reg.Substring(1);
		}

		private static string Operand(string op, bool exact)
		{
			if (op.StartsWith('#'))
			{
				return op.Substring(1);
			}
			return ReadReg(op, exact);
		}

		private static string? Shifted(string value, string shift)
		{
			string[] array = shift.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			if (array.Length == 0)
			{
				return value;
			}
			string value2 = ((array.Length > 1) ? array[1].TrimStart('#') : "0");
			return array[0] switch
			{
				"lsl" => $"({value} << {value2})", 
				"lsr" => $"({value} >> {value2})", 
				"asr" => $"((int64_t){value} >> {value2})", 
				"sxtw" => "(int64_t)(int32_t)" + value, 
				"uxtw" => "(uint32_t)" + value, 
				_ => null, 
			};
		}

		private static int ParseShift(string s)
		{
			if (!int.TryParse(s.Replace("lsl", "").Replace("#", "").Trim(), out var result))
			{
				return 0;
			}
			return result;
		}

		private static ulong? Target(string op)
		{
			if (!op.StartsWith("#0x", StringComparison.Ordinal) || !ulong.TryParse(op.AsSpan(3), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var result))
			{
				return null;
			}
			return result;
		}

		private static bool IsImm(string op)
		{
			return op.StartsWith('#');
		}

		private static bool IsWide(string reg)
		{
			return !reg.StartsWith('w');
		}

		private static bool IsZeroReg(string reg)
		{
			if (reg == "xzr" || reg == "wzr")
			{
				return true;
			}
			return false;
		}

		private static bool IsGpr(string reg)
		{
			bool flag = reg.Length >= 2;
			if (flag)
			{
				char c = reg[0];
				bool flag2 = ((c == 'w' || c == 'x') ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				if (!char.IsDigit(reg[1]))
				{
					return IsZeroReg(reg);
				}
				return true;
			}
			return false;
		}

		private static bool IsZero(string s)
		{
			if (s == "0" || s == "0x0")
			{
				return true;
			}
			return false;
		}

		private static uint Word(Instruction i)
		{
			if (i.Bytes.Length != 4)
			{
				return 0u;
			}
			return BinaryPrimitives.ReadUInt32LittleEndian(i.Bytes);
		}

		private static List<string> Split(string ops)
		{
			List<string> list = new List<string>();
			int num = 0;
			int num2 = 0;
			for (int i = 0; i < ops.Length; i++)
			{
				if (ops[i] == '[')
				{
					num++;
				}
				else if (ops[i] == ']')
				{
					num--;
				}
				else if (ops[i] == ',' && num == 0)
				{
					int num3 = num2;
					list.Add(ops.Substring(num3, i - num3).Trim());
					num2 = i + 1;
				}
			}
			string text = ops.Substring(num2).Trim();
			if (text.Length > 0)
			{
				list.Add(text);
			}
			return list;
		}
	}

	public const string Banner = "// Best-effort pseudocode: unstructured, argument counts and types are guesses. Verify against the disassembly.";

	public static string Generate(BinaryImage image, Function fn)
	{
		if (fn.Instructions.Count == 0)
		{
			return "// Best-effort pseudocode: unstructured, argument counts and types are guesses. Verify against the disassembly.\n// (function not disassembled)";
		}
		return new Generator(image, fn).Run();
	}
}
