using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public static class StackFrame
{
	private sealed class Slot
	{
		public long Offset;

		public int Bytes;

		public bool IsFloat;

		public bool Conflict;

		public int Accesses;
	}

	private const int EscapeExtent = 128;

	[ThreadStatic]
	private static HashSet<long>? _readSlots;

	private static HashSet<long> readSlots => _readSlots ?? (_readSlots = new HashSet<long>());

	public static void Run(IrFunction fn)
	{
		RemoveCalleeSaves(fn);
		PromoteSlots(fn);
	}

	private static bool IsCalleeSaved(Var v)
	{
		if (v.Class == RegClass.Int)
		{
			int reg = v.Reg;
			if (reg >= 19 && reg <= 30)
			{
				return true;
			}
		}
		if (v.Class == RegClass.Float)
		{
			int reg = v.Reg;
			if (reg >= 8)
			{
				return reg <= 15;
			}
			return false;
		}
		return false;
	}

	private static void RemoveCalleeSaves(IrFunction fn)
	{
		HashSet<Var> hashSet = new HashSet<Var>();
		Dictionary<long, (Var Reg, int Bytes, StoreStmt Store)> saves = new Dictionary<long, (Var, int, StoreStmt)>();
		foreach (Stmt stmt2 in fn.Entry.Stmts)
		{
			if (stmt2 is StoreStmt { Address: StackAddr address } storeStmt)
			{
				Var var = SavedRegister(storeStmt.Value);
				if (var != null && IsCalleeSaved(var) && !hashSet.Contains(var) && !saves.ContainsKey(address.Offset))
				{
					saves[address.Offset] = (var, storeStmt.Bytes, storeStmt);
				}
			}
			foreach (Var item3 in stmt2.Defs())
			{
				hashSet.Add(item3);
			}
			if (stmt2 is CallStmt)
			{
				break;
			}
		}
		if (saves.Count == 0)
		{
			return;
		}
		Dictionary<long, int> dictionary = new Dictionary<long, int>();
		Dictionary<long, List<(Block, Assign)>> dictionary2 = new Dictionary<long, List<(Block, Assign)>>();
		HashSet<long> bad = new HashSet<long>();
		foreach (Block block2 in fn.Blocks)
		{
			foreach (Stmt s in block2.Stmts)
			{
				Stmt stmt = s;
				if (stmt is StoreStmt storeStmt2)
				{
					if (storeStmt2.Address is StackAddr stackAddr)
					{
						StackAddr stackAddr2 = stackAddr;
						StoreStmt storeStmt3 = storeStmt2;
						if (saves.TryGetValue(stackAddr2.Offset, out (Var, int, StoreStmt) value))
						{
							if (storeStmt3 == value.Item3)
							{
								dictionary[stackAddr2.Offset] = dictionary.GetValueOrDefault(stackAddr2.Offset) + 1;
							}
							else
							{
								bad.Add(stackAddr2.Offset);
							}
							continue;
						}
						foreach (long key2 in saves.Keys)
						{
							if (Overlaps(stackAddr2.Offset, storeStmt3.Bytes, key2, saves[key2].Bytes))
							{
								bad.Add(key2);
							}
						}
						continue;
					}
				}
				else if (stmt is Assign { Value: Load { Addr: StackAddr addr } value2 } assign)
				{
					StackAddr stackAddr3 = addr;
					Load load = value2;
					Assign assign2 = assign;
					if (saves.TryGetValue(stackAddr3.Offset, out (Var, int, StoreStmt) value3))
					{
						if (assign2.Dst.Class == value3.Item1.Class && assign2.Dst.Reg == value3.Item1.Reg && load.Bytes == value3.Item2)
						{
							if (!dictionary2.TryGetValue(stackAddr3.Offset, out var value4))
							{
								value4 = (dictionary2[stackAddr3.Offset] = new List<(Block, Assign)>());
							}
							value4.Add((block2, assign2));
						}
						else
						{
							bad.Add(stackAddr3.Offset);
						}
						continue;
					}
				}
				foreach (Expr item4 in s.Operands())
				{
					ExprUtil.Visit(item4, delegate(Expr n)
					{
						if (n is Load { Addr: StackAddr addr2 } load2)
						{
							foreach (long key3 in saves.Keys)
							{
								if (Overlaps(addr2.Offset, load2.Bytes, key3, saves[key3].Bytes))
								{
									bad.Add(key3);
								}
							}
						}
						if (n is StackAddr stackAddr4)
						{
							if (s is Assign assign3)
							{
								Var dst = assign3.Dst;
								if (dst != null && dst.Class == RegClass.Int && dst.Reg == 29)
								{
									return;
								}
							}
							foreach (long key4 in saves.Keys)
							{
								if (stackAddr4.Offset <= key4 && key4 < stackAddr4.Offset + 16 && stackAddr4.Offset >= key4 - 15)
								{
									bad.Add(key4);
								}
							}
						}
					});
				}
			}
		}
		foreach (KeyValuePair<long, (Var, int, StoreStmt)> item5 in saves)
		{
			item5.Deconstruct(out var key, out var value5);
			(Var, int, StoreStmt) tuple = value5;
			long num = key;
			StoreStmt item = tuple.Item3;
			if (bad.Contains(num))
			{
				continue;
			}
			item.Block.Stmts.Remove(item);
			if (!dictionary2.TryGetValue(num, out var value6))
			{
				continue;
			}
			foreach (var (block, item2) in value6)
			{
				block.Stmts.Remove(item2);
			}
		}
	}

	private static Var? SavedRegister(Expr value)
	{
		if (!(value is VarRef varRef))
		{
			if (value is Trunc { A: VarRef a } && a.Var.IsArch)
			{
				return a.Var;
			}
		}
		else if (varRef.Var.IsArch)
		{
			return varRef.Var;
		}
		return null;
	}

	private static bool Overlaps(long a, int an, long b, int bn)
	{
		if (a < b + bn)
		{
			return b < a + an;
		}
		return false;
	}

	private static void PromoteSlots(IrFunction fn)
	{
		readSlots.Clear();
		Dictionary<long, Slot> slots = new Dictionary<long, Slot>();
		List<long> list = new List<long>();
		HashSet<long> hashSet = new HashSet<long>();
		foreach (Block block in fn.Blocks)
		{
			foreach (Stmt stmt3 in block.Stmts)
			{
				Stmt stmt = stmt3;
				if (stmt is StoreStmt storeStmt)
				{
					if (storeStmt.Address is StackAddr stackAddr)
					{
						Access(stackAddr.Offset, storeStmt.Bytes, storeStmt.IsFloat);
						if (storeStmt.CallArgHint)
						{
							hashSet.Add(stackAddr.Offset);
						}
						ScanEscapes(storeStmt.Value, list, fn);
						continue;
					}
				}
				else if (stmt is Assign assign)
				{
					Var dst = assign.Dst;
					if (dst != null && dst.Class == RegClass.Int && dst.Reg == 29 && assign.Value is StackAddr stackAddr2 && fn.FramePointer == stackAddr2.Offset)
					{
						continue;
					}
				}
				foreach (Expr item in stmt3.Operands())
				{
					ScanOperand(item, stmt3, slots, list, fn, Access);
				}
			}
		}
		List<Slot> list2 = slots.Values.OrderBy((Slot s) => s.Offset).ToList();
		for (int num = 0; num < list2.Count; num++)
		{
			for (int num2 = num + 1; num2 < list2.Count && list2[num2].Offset < list2[num].Offset + list2[num].Bytes; num2++)
			{
				list2[num].Conflict = true;
				list2[num2].Conflict = true;
			}
		}
		foreach (Slot item2 in list2)
		{
			foreach (long item3 in list)
			{
				if (item2.Offset + item2.Bytes > item3 && item2.Offset < item3 + 128)
				{
					item2.Conflict = true;
				}
			}
		}
		foreach (Slot item4 in list2)
		{
			if (hashSet.Contains(item4.Offset) && !readSlots.Contains(item4.Offset))
			{
				item4.Conflict = true;
			}
		}
		Dictionary<long, Slot> promoted = list2.Where(delegate(Slot s)
		{
			bool flag = !s.Conflict;
			if (flag)
			{
				int bytes = s.Bytes;
				bool flag2 = (((uint)(bytes - 1) <= 1u || bytes == 4 || bytes == 8) ? true : false);
				flag = flag2;
			}
			return flag;
		}).ToDictionary((Slot s) => s.Offset);
		if (promoted.Count == 0)
		{
			return;
		}
		foreach (Slot value4 in promoted.Values)
		{
			VarFor(value4).Bits = (value4.IsFloat ? Math.Max(32, value4.Bytes * 8) : 64);
		}
		foreach (Block block2 in fn.Blocks)
		{
			for (int num3 = 0; num3 < block2.Stmts.Count; num3++)
			{
				Stmt stmt2 = block2.Stmts[num3];
				if (stmt2 is StoreStmt { Address: StackAddr address } storeStmt2 && promoted.TryGetValue(address.Offset, out var value))
				{
					Expr expr = Rewrite(storeStmt2.Value);
					if (!value.IsFloat && value.Bytes < 8)
					{
						expr = new Trunc(expr, value.Bytes * 8);
					}
					Assign value2 = new Assign(VarFor(value), expr)
					{
						Addr = stmt2.Addr,
						Block = block2
					};
					block2.Stmts[num3] = value2;
				}
				else
				{
					stmt2.MapExprs(Rewrite);
				}
			}
		}
		void Access(long off, int bytes, bool isFloat)
		{
			if (!slots.TryGetValue(off, out Slot value3))
			{
				Dictionary<long, Slot> dictionary = slots;
				Slot obj = new Slot
				{
					Offset = off,
					Bytes = bytes,
					IsFloat = isFloat
				};
				value3 = obj;
				dictionary[off] = obj;
			}
			else if (value3.Bytes != bytes || value3.IsFloat != isFloat)
			{
				value3.Conflict = true;
			}
			value3.Accesses++;
		}
		Expr Rewrite(Expr e)
		{
			return ExprUtil.Map(e, delegate(Expr n)
			{
				if (n is Load { Addr: StackAddr addr } load && promoted.TryGetValue(addr.Offset, out var value3) && value3.Bytes == load.Bytes && value3.IsFloat == load.IsFloat)
				{
					Expr expr2 = new VarRef(VarFor(value3));
					if (value3.IsFloat)
					{
						return expr2;
					}
					if (value3.Bytes != 8)
					{
						return new Ext(load.Signed, value3.Bytes * 8, expr2);
					}
					return expr2;
				}
				return n;
			});
		}
		Var VarFor(Slot s)
		{
			return fn.Arch(RegClass.Stack, (int)s.Offset);
		}
	}

	private static void ScanOperand(Expr op, Stmt owner, Dictionary<long, Slot> slots, List<long> escapes, IrFunction fn, Action<long, int, bool> access)
	{
		if (!(op is StackAddr stackAddr) || fn.FramePointer != stackAddr.Offset || !(owner is StoreStmt))
		{
			Walk(op);
		}
		void Walk(Expr e)
		{
			if (e is Load load)
			{
				if (load.Addr is StackAddr stackAddr2)
				{
					access(stackAddr2.Offset, load.Bytes, load.IsFloat);
					readSlots.Add(stackAddr2.Offset);
					return;
				}
			}
			else if (e is StackAddr stackAddr3)
			{
				escapes.Add(stackAddr3.Offset);
				return;
			}
			if (!(e is Bin bin))
			{
				if (!(e is Un un))
				{
					if (!(e is Trunc trunc))
					{
						if (!(e is Ext ext))
						{
							if (!(e is FBin fBin))
							{
								if (!(e is FUn fUn))
								{
									if (!(e is Cvt cvt))
									{
										if (!(e is Load load2))
										{
											if (!(e is Select obj))
											{
												if (e is Intrinsic intrinsic)
												{
													foreach (Expr arg in intrinsic.Args)
													{
														Walk(arg);
													}
													return;
												}
												if (!(e is FlagsSub flagsSub))
												{
													if (!(e is FlagsAdd flagsAdd))
													{
														if (!(e is FlagsTest flagsTest))
														{
															if (!(e is FlagsFloat flagsFloat))
															{
																if (!(e is FlagsSelect flagsSelect))
																{
																	if (!(e is Cmp cmp))
																	{
																		if (e is CcOf ccOf)
																		{
																			Walk(ccOf.Flags);
																		}
																	}
																	else
																	{
																		Walk(cmp.A);
																		Walk(cmp.B);
																	}
																}
																else
																{
																	Walk(flagsSelect.Cond);
																	Walk(flagsSelect.IfTrue);
																	Walk(flagsSelect.IfFalse);
																}
															}
															else
															{
																Walk(flagsFloat.A);
																Walk(flagsFloat.B);
															}
														}
														else
														{
															Walk(flagsTest.A);
															Walk(flagsTest.B);
														}
													}
													else
													{
														Walk(flagsAdd.A);
														Walk(flagsAdd.B);
													}
												}
												else
												{
													Walk(flagsSub.A);
													Walk(flagsSub.B);
												}
											}
											else
											{
												Walk(obj.Cond);
												Walk(obj.IfTrue);
												Walk(obj.IfFalse);
											}
										}
										else
										{
											Walk(load2.Addr);
										}
									}
									else
									{
										Walk(cvt.A);
									}
								}
								else
								{
									Walk(fUn.A);
								}
							}
							else
							{
								Walk(fBin.A);
								Walk(fBin.B);
							}
						}
						else
						{
							Walk(ext.A);
						}
					}
					else
					{
						Walk(trunc.A);
					}
				}
				else
				{
					Walk(un.A);
				}
			}
			else
			{
				Walk(bin.A);
				Walk(bin.B);
			}
		}
	}

	private static void ScanEscapes(Expr value, List<long> escapes, IrFunction fn)
	{
		if (value is StackAddr stackAddr && fn.FramePointer == stackAddr.Offset)
		{
			return;
		}
		ExprUtil.Visit(value, delegate(Expr n)
		{
			if (n is StackAddr stackAddr2)
			{
				escapes.Add(stackAddr2.Offset);
			}
		});
	}
}
