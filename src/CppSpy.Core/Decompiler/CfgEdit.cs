using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public static class CfgEdit
{
	public static void Relink(IrFunction fn)
	{
		foreach (Block block in fn.Blocks)
		{
			block.Preds.Clear();
			block.Succs.Clear();
		}
		foreach (Block block2 in fn.Blocks)
		{
			foreach (Block item in Cfg.SuccessorsOf(block2))
			{
				if (!block2.Succs.Contains(item))
				{
					block2.Succs.Add(item);
				}
				if (!item.Preds.Contains(block2))
				{
					item.Preds.Add(block2);
				}
			}
		}
	}

	public static void SetTerminator(IrFunction fn, Block b, Terminator t)
	{
		List<Block> list = Cfg.SuccessorsOf(b).ToList();
		t.Addr = b.Term?.Addr ?? t.Addr;
		t.Block = b;
		if (b.Term != null)
		{
			List<Stmt> stmts = b.Stmts;
			stmts[stmts.Count - 1] = t;
		}
		else
		{
			b.Stmts.Add(t);
		}
		HashSet<Block> hashSet = Cfg.SuccessorsOf(b).ToHashSet();
		foreach (Block item in list)
		{
			if (hashSet.Contains(item))
			{
				continue;
			}
			foreach (PhiNode phi in item.Phis)
			{
				phi.Inputs.Remove(b);
			}
		}
		Relink(fn);
	}

	public static bool PruneUnreachable(IrFunction fn)
	{
		Relink(fn);
		HashSet<Block> reach = new HashSet<Block>();
		Stack<Block> stack = new Stack<Block>();
		stack.Push(fn.Entry);
		while (stack.Count > 0)
		{
			Block block = stack.Pop();
			if (!reach.Add(block))
			{
				continue;
			}
			foreach (Block succ in block.Succs)
			{
				stack.Push(succ);
			}
		}
		if (reach.Count == fn.Blocks.Count)
		{
			return false;
		}
		fn.Blocks.RemoveAll((Block item) => !reach.Contains(item));
		Relink(fn);
		foreach (Block b in fn.Blocks)
		{
			foreach (PhiNode phi in b.Phis)
			{
				foreach (Block item in phi.Inputs.Keys.Where((Block k) => !b.Preds.Contains(k)).ToList())
				{
					phi.Inputs.Remove(item);
				}
			}
		}
		for (int num = 0; num < fn.Blocks.Count; num++)
		{
			fn.Blocks[num].Index = num;
		}
		return true;
	}

	public static bool Simplify(IrFunction fn)
	{
		bool flag = false;
		bool flag2 = true;
		while (flag2)
		{
			flag2 = false;
			Relink(fn);
			foreach (Block item in fn.Blocks.ToList())
			{
				if (!(item.Term is Jump jump))
				{
					continue;
				}
				Block target = jump.Target;
				if (target == item || target == fn.Entry || target.Preds.Count != 1)
				{
					continue;
				}
				foreach (PhiNode item2 in target.Phis.ToList())
				{
					Expr value = ((item2.Inputs.Count > 0) ? item2.Inputs.Values.First() : new Undef());
					Assign assign = new Assign(item2.Dst, value)
					{
						Block = item,
						Addr = jump.Addr
					};
					item2.Dst.PhiDef = null;
					item2.Dst.Def = assign;
					item.Stmts.Insert(item.Stmts.Count - 1, assign);
				}
				target.Phis.Clear();
				item.Stmts.RemoveAt(item.Stmts.Count - 1);
				foreach (Stmt stmt in target.Stmts)
				{
					stmt.Block = item;
					item.Stmts.Add(stmt);
				}
				foreach (Block item3 in Cfg.SuccessorsOf(item).ToList())
				{
					foreach (PhiNode phi in item3.Phis)
					{
						if (phi.Inputs.Remove(target, out Expr value2))
						{
							phi.Inputs[item] = value2;
						}
					}
				}
				fn.Blocks.Remove(target);
				flag2 = (flag = true);
				break;
			}
		}
		if (flag)
		{
			for (int i = 0; i < fn.Blocks.Count; i++)
			{
				fn.Blocks[i].Index = i;
			}
		}
		Relink(fn);
		return flag;
	}

	public static bool BypassEmptyBlocks(IrFunction fn)
	{
		bool flag = false;
		foreach (Block item in fn.Blocks.ToList())
		{
			if (item == fn.Entry || item.Phis.Count > 0 || item.Stmts.Count != 1 || !(item.Stmts[0] is Jump jump) || jump.Target == item)
			{
				continue;
			}
			Block target = jump.Target;
			if (target.Phis.Count > 0)
			{
				continue;
			}
			using (List<Block>.Enumerator enumerator2 = item.Preds.ToList().GetEnumerator())
			{
				bool flag2;
				for (; enumerator2.MoveNext(); flag = flag || flag2)
				{
					Block current2 = enumerator2.Current;
					flag2 = true;
					Terminator term = current2.Term;
					if (!(term is Jump jump2))
					{
						if (term is CondJump condJump)
						{
							if (condJump.IfTrue == item)
							{
								condJump.IfTrue = target;
							}
							if (condJump.IfFalse == item)
							{
								condJump.IfFalse = target;
							}
							continue;
						}
						if (term is SwitchJump switchJump)
						{
							for (int i = 0; i < switchJump.Cases.Count; i++)
							{
								if (switchJump.Cases[i] == item)
								{
									switchJump.Cases[i] = target;
								}
							}
							if (switchJump.Default == item)
							{
								switchJump.Default = target;
							}
							continue;
						}
					}
					else if (jump2.Target == item)
					{
						jump2.Target = target;
						continue;
					}
					flag2 = false;
				}
			}
			Relink(fn);
		}
		if (flag)
		{
			PruneUnreachable(fn);
		}
		return flag;
	}
}
