using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public static class Backend
{
	private sealed class Pending
	{
		public required Var Var { get; init; }

		public required Assign Def { get; init; }

		public required bool Ordered { get; init; }

		public bool Effectful { get; init; }
	}

	public static bool DuplicateSmallReturns(IrFunction fn)
	{
		bool flag = false;
		foreach (Block item3 in fn.Blocks.ToList())
		{
			if (!(item3.Term is Return) || item3 == fn.Entry || item3.Preds.Count < 2 || item3.Preds.Count > 6 || item3.Phis.Count == 0 || item3.Stmts.Count > 8 || item3.Stmts.Any(delegate(Stmt s)
			{
				bool flag2 = ((s is Assign || s is ExprStmt || s is Return) ? true : false);
				return !flag2;
			}) || item3.Stmts.Count((Stmt s) => s is ExprStmt || (s is Assign assign2 && ExprUtil.HasCall(assign2.Value))) > 2)
			{
				continue;
			}
			foreach (Block item4 in item3.Preds.ToList())
			{
				Dictionary<Var, Expr> map = new Dictionary<Var, Expr>();
				foreach (PhiNode phi in item3.Phis)
				{
					map[phi.Dst] = (phi.Inputs.TryGetValue(item4, out Expr value) ? value : new Undef());
				}
				Block block = new Block(item3.Addr)
				{
					Index = fn.Blocks.Count
				};
				foreach (Stmt stmt2 in item3.Stmts)
				{
					if (!(stmt2 is Assign assign))
					{
						if (!(stmt2 is ExprStmt exprStmt))
						{
							if (stmt2 is Return obj)
							{
								Return item = new Return
								{
									Addr = obj.Addr,
									Block = block,
									Value = (((object)obj.Value == null) ? null : Apply(obj.Value))
								};
								block.Stmts.Add(item);
							}
						}
						else
						{
							block.Stmts.Add(new ExprStmt(Apply(exprStmt.Value))
							{
								Addr = exprStmt.Addr,
								Block = block
							});
						}
					}
					else
					{
						Var var = new Var(assign.Dst.Class, assign.Dst.Reg, assign.Dst.Version)
						{
							Bits = assign.Dst.Bits,
							Type = assign.Dst.Type
						};
						Assign item2 = (Assign)(var.Def = new Assign(var, Apply(assign.Value))
						{
							Addr = assign.Addr,
							Block = block
						});
						map[assign.Dst] = new VarRef(var);
						block.Stmts.Add(item2);
					}
				}
				Terminator term = item4.Term;
				if (!(term is Jump jump))
				{
					if (!(term is CondJump condJump))
					{
						if (!(term is SwitchJump switchJump))
						{
							continue;
						}
						for (int num = 0; num < switchJump.Cases.Count; num++)
						{
							if (switchJump.Cases[num] == item3)
							{
								switchJump.Cases[num] = block;
							}
						}
						if (switchJump.Default == item3)
						{
							switchJump.Default = block;
						}
					}
					else
					{
						if (condJump.IfTrue == item3)
						{
							condJump.IfTrue = block;
						}
						if (condJump.IfFalse == item3)
						{
							condJump.IfFalse = block;
						}
					}
				}
				else
				{
					if (jump.Target != item3)
					{
						continue;
					}
					jump.Target = block;
				}
				fn.Blocks.Add(block);
				flag = true;
				Expr Apply(Expr e)
				{
					Expr value2;
					return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !map.TryGetValue(varRef.Var, out value2)) ? n : value2);
				}
			}
			if (flag)
			{
				CfgEdit.Relink(fn);
				if (item3.Preds.Count == 0)
				{
					fn.Blocks.Remove(item3);
				}
			}
		}
		if (flag)
		{
			CfgEdit.Relink(fn);
			for (int num2 = 0; num2 < fn.Blocks.Count; num2++)
			{
				fn.Blocks[num2].Index = num2;
			}
		}
		return flag;
	}

	public static void EliminatePhis(IrFunction fn)
	{
		foreach (Block item2 in fn.Blocks.ToList())
		{
			if (item2.Phis.Count == 0)
			{
				continue;
			}
			List<PhiNode> list = item2.Phis.ToList();
			item2.Phis.Clear();
			foreach (Block item3 in item2.Preds.ToList())
			{
				List<(Var, Expr)> list2 = new List<(Var, Expr)>();
				foreach (PhiNode item4 in list)
				{
					if (item4.Inputs.TryGetValue(item3, out Expr value) && (!(value is VarRef varRef) || varRef.Var != item4.Dst) && !(value is Undef))
					{
						list2.Add((item4.Dst, value));
					}
				}
				if (list2.Count == 0)
				{
					continue;
				}
				Block block = item3;
				if (item3.Succs.Count > 1)
				{
					Block block2 = new Block(item2.Addr)
					{
						Index = fn.Blocks.Count
					};
					Jump item = new Jump(item2)
					{
						Block = block2
					};
					block2.Stmts.Add(item);
					fn.Blocks.Add(block2);
					Terminator term = item3.Term;
					if (!(term is CondJump condJump))
					{
						if (term is SwitchJump switchJump)
						{
							for (int i = 0; i < switchJump.Cases.Count; i++)
							{
								if (switchJump.Cases[i] == item2)
								{
									switchJump.Cases[i] = block2;
								}
							}
							if (switchJump.Default == item2)
							{
								switchJump.Default = block2;
							}
						}
					}
					else if (condJump.IfTrue == item2)
					{
						condJump.IfTrue = block2;
					}
					else
					{
						condJump.IfFalse = block2;
					}
					block = block2;
					CfgEdit.Relink(fn);
				}
				int num = block.Stmts.Count - 1;
				foreach (Stmt item5 in Sequentialize(list2, block))
				{
					block.Stmts.Insert(num++, item5);
				}
			}
		}
		for (int j = 0; j < fn.Blocks.Count; j++)
		{
			fn.Blocks[j].Index = j;
		}
	}

	private static List<Stmt> Sequentialize(List<(Var Dst, Expr Src)> copies, Block block)
	{
		List<Stmt> list = new List<Stmt>();
		List<(Var Dst, Expr Src)> pending = new List<(Var, Expr)>(copies);
		while (pending.Count > 0)
		{
			int num = pending.FindIndex(((Var Dst, Expr Src) c) => !pending.Any<(Var, Expr)>(((Var Dst, Expr Src) o) => o.Dst != c.Dst && Reads(o.Src, c.Dst)));
			if (num >= 0)
			{
				(Var, Expr) tuple = pending[num];
				list.Add(new Assign(tuple.Item1, tuple.Item2)
				{
					Block = block,
					Addr = (block.Term?.Addr ?? 0)
				});
				var (var, _) = tuple;
				if (var.Def == null)
				{
					Stmt stmt = (var.Def = list[list.Count - 1]);
				}
				pending.RemoveAt(num);
				continue;
			}
			(Var Dst, Expr Src) first = pending[0];
			Var tmp = Il2CppLowering.NewTemp(first.Dst.Type);
			tmp.Bits = first.Dst.Bits;
			list.Add(new Assign(tmp, new VarRef(first.Dst))
			{
				Block = block
			});
			for (int num2 = 0; num2 < pending.Count; num2++)
			{
				pending[num2] = (pending[num2].Dst, ExprUtil.Map(pending[num2].Src, (Expr n) => (!(n is VarRef varRef) || varRef.Var != first.Dst) ? n : new VarRef(tmp)));
			}
		}
		return list;
	}

	private static bool Reads(Expr e, Var v)
	{
		bool found = false;
		ExprUtil.Visit(e, delegate(Expr n)
		{
			if (n is VarRef varRef && varRef.Var == v)
			{
				found = true;
			}
		});
		return found;
	}

	public static void MergeConditions(IrFunction fn)
	{
		bool flag = true;
		int num = 0;
		while (flag && num++ < 10000)
		{
			flag = false;
			CfgEdit.Relink(fn);
			foreach (Block item in fn.Blocks.ToList())
			{
				if (!(item.Term is CondJump condJump))
				{
					continue;
				}
				Expr cond = condJump.Cond;
				Block ifFalse = condJump.IfFalse;
				if (ifFalse != item && IsConditionOnly(ifFalse) && ifFalse.Term is CondJump condJump2)
				{
					if (condJump2.IfTrue == condJump.IfTrue)
					{
						Replace(fn, item, new CondJump(Simplify.Fold(new BoolOr(cond, condJump2.Cond)), condJump.IfTrue, condJump2.IfFalse), ifFalse);
						flag = true;
						break;
					}
					if (condJump2.IfFalse == condJump.IfTrue)
					{
						Replace(fn, item, new CondJump(Simplify.Fold(new BoolOr(cond, Simplify.Fold(new BoolNot(condJump2.Cond)))), condJump.IfTrue, condJump2.IfTrue), ifFalse);
						flag = true;
						break;
					}
				}
				Block ifTrue = condJump.IfTrue;
				if (ifTrue != item && IsConditionOnly(ifTrue) && ifTrue.Term is CondJump condJump3)
				{
					if (condJump3.IfFalse == condJump.IfFalse)
					{
						Replace(fn, item, new CondJump(Simplify.Fold(new BoolAnd(cond, condJump3.Cond)), condJump3.IfTrue, condJump.IfFalse), ifTrue);
						flag = true;
						break;
					}
					if (condJump3.IfTrue == condJump.IfFalse)
					{
						Replace(fn, item, new CondJump(Simplify.Fold(new BoolAnd(cond, Simplify.Fold(new BoolNot(condJump3.Cond)))), condJump3.IfFalse, condJump.IfFalse), ifTrue);
						flag = true;
						break;
					}
				}
			}
		}
		for (int i = 0; i < fn.Blocks.Count; i++)
		{
			fn.Blocks[i].Index = i;
		}
	}

	private static bool IsConditionOnly(Block b)
	{
		if (b.Phis.Count == 0 && b.Stmts.Count == 1 && b.Stmts[0] is CondJump)
		{
			return b.Preds.Count == 1;
		}
		return false;
	}

	private static void Replace(IrFunction fn, Block b, CondJump merged, Block removed)
	{
		merged.Addr = b.Term.Addr;
		merged.Block = b;
		List<Stmt> stmts = b.Stmts;
		stmts[stmts.Count - 1] = merged;
		fn.Blocks.Remove(removed);
		CfgEdit.Relink(fn);
	}

	public static void Inline(IrFunction fn)
	{
		for (int i = 0; i < 4; i++)
		{
			Dictionary<Var, int> dictionary = new Dictionary<Var, int>();
			Dictionary<Var, int> dictionary2 = new Dictionary<Var, int>();
			foreach (Block block in fn.Blocks)
			{
				foreach (Stmt stmt in block.Stmts)
				{
					foreach (Var item in stmt.Defs())
					{
						dictionary[item] = dictionary.GetValueOrDefault(item) + 1;
					}
					foreach (Expr item2 in stmt.Operands())
					{
						ExprUtil.CountVars(item2, dictionary2);
					}
				}
			}
			bool flag = false;
			foreach (Block block2 in fn.Blocks)
			{
				flag |= InlineBlock(block2, dictionary, dictionary2);
			}
			if (!flag)
			{
				break;
			}
		}
	}

	private static bool InlineBlock(Block b, Dictionary<Var, int> defs, Dictionary<Var, int> uses)
	{
		bool result = false;
		List<Pending> pending = new List<Pending>();
		for (int num = 0; num < b.Stmts.Count; num++)
		{
			Stmt stmt = b.Stmts[num];
			List<Pending> usedInOrder = new List<Pending>();
			bool effectSeen = false;
			HashSet<Pending> disqualified = new HashSet<Pending>();
			foreach (Expr item2 in stmt.Operands())
			{
				ExprUtil.Visit(item2, delegate(Expr n)
				{
					VarRef vr = n as VarRef;
					if ((object)vr != null)
					{
						Pending pending2 = pending.FirstOrDefault((Pending x) => x.Var == vr.Var);
						if (pending2 != null)
						{
							usedInOrder.Add(pending2);
							if (pending2.Ordered && effectSeen)
							{
								disqualified.Add(pending2);
							}
						}
					}
					else if ((n is CallExpr || n is NewObject || n is NewWithCtor || n is NewValue || n is NewArray || n is BoxOf || n is IsInstOf) ? true : false)
					{
						effectSeen = true;
					}
				});
			}
			HashSet<Pending> hashSet = new HashSet<Pending>(usedInOrder.Where((Pending p) => !p.Ordered));
			List<Pending> list = pending.Where((Pending p) => p.Ordered).ToList();
			List<Pending> list2 = usedInOrder.Where((Pending p) => p.Ordered && !disqualified.Contains(p)).ToList();
			int num2 = 0;
			int num3 = list.Count - 1;
			while (num3 >= 0 && list2.Contains(list[num3]))
			{
				num2++;
				num3--;
			}
			if (num2 > 0)
			{
				List<Pending> list3 = list.Skip(list.Count - num2).ToList();
				List<Pending> list4 = list2.Where(list3.Contains).ToList();
				if (list4.Count == list3.Count && list4.Zip(list3).All(((Pending First, Pending Second) t) => t.First == t.Second))
				{
					foreach (Pending item3 in list3)
					{
						hashSet.Add(item3);
					}
				}
				else
				{
					Pending item = list3[list3.Count - 1];
					if (list2.Contains(item) && list2.IndexOf(item) == list2.Count - 1)
					{
						hashSet.Add(item);
					}
				}
			}
			if (hashSet.Count > 0)
			{
				Dictionary<Var, Expr> map = hashSet.ToDictionary((Pending p) => p.Var, (Pending p) => p.Def.Value);
				stmt.MapExprs((Expr e) => ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !map.TryGetValue(varRef.Var, out var value2)) ? n : value2));
				foreach (Pending item4 in hashSet)
				{
					int num4 = b.Stmts.IndexOf(item4.Def);
					b.Stmts.RemoveAt(num4);
					if (num4 < num)
					{
						num--;
					}
					pending.Remove(item4);
				}
				result = true;
			}
			foreach (Var d in stmt.Defs())
			{
				if (d.PhiDef != null || defs.GetValueOrDefault(d) > 1)
				{
					pending.RemoveAll((Pending p) => Reads(p.Def.Value, d));
				}
			}
			if ((stmt is StoreStmt || stmt is ExprStmt || stmt is AsmStmt) ? true : false)
			{
				goto IL_03f1;
			}
			if (stmt is Assign assign)
			{
				Expr value = assign.Value;
				if (HasCall(value))
				{
					goto IL_03f1;
				}
			}
			goto IL_0421;
			IL_03f1:
			pending.RemoveAll((Pending p) => p.Ordered);
			goto IL_0421;
			IL_0421:
			if (stmt is Assign assign2 && assign2.Dst.PhiDef == null && defs.GetValueOrDefault(assign2.Dst) == 1 && uses.GetValueOrDefault(assign2.Dst) == 1 && !IsPinned(assign2))
			{
				bool flag = HasCall(assign2.Value);
				bool flag2 = ExprUtil.ReadsMemory(assign2.Value);
				pending.Add(new Pending
				{
					Var = assign2.Dst,
					Def = assign2,
					Ordered = (flag || flag2),
					Effectful = flag
				});
			}
		}
		return result;
	}

	private static bool IsPinned(Assign a)
	{
		return a.Dst.Name != null;
	}

	private static bool HasCall(Expr e)
	{
		bool found = false;
		ExprUtil.Visit(e, delegate(Expr n)
		{
			if ((n is CallExpr || n is NewObject || n is NewWithCtor || n is NewValue || n is NewArray || n is BoxOf || n is IsInstOf) ? true : false)
			{
				found = true;
			}
		});
		return found;
	}
}
