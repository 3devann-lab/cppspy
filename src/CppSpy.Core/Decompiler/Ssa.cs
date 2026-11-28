using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public static class Ssa
{
	public static void Build(IrFunction fn, Cfg cfg)
	{
		Dictionary<Var, HashSet<Block>> dictionary = new Dictionary<Var, HashSet<Block>>();
		HashSet<Var> global = new HashSet<Var>();
		foreach (Block item4 in cfg.Rpo)
		{
			HashSet<Var> killed = new HashSet<Var>();
			foreach (Stmt stmt in item4.Stmts)
			{
				foreach (Expr item5 in stmt.Operands())
				{
					ExprUtil.Visit(item5, delegate(Expr n)
					{
						if (n is VarRef varRef && varRef.Var.IsArch && !killed.Contains(varRef.Var))
						{
							global.Add(varRef.Var);
						}
					});
				}
				foreach (Var item6 in stmt.Defs())
				{
					killed.Add(item6);
					if (!dictionary.TryGetValue(item6, out var value))
					{
						value = (dictionary[item6] = new HashSet<Block>());
					}
					value.Add(item4);
				}
			}
		}
		Dictionary<Block, Dictionary<Var, PhiNode>> dictionary2 = new Dictionary<Block, Dictionary<Var, PhiNode>>();
		foreach (var (var2, collection) in dictionary)
		{
			if (!global.Contains(var2))
			{
				continue;
			}
			Stack<Block> stack = new Stack<Block>(collection);
			HashSet<Block> hashSet3 = new HashSet<Block>();
			HashSet<Block> hashSet4 = new HashSet<Block>(collection);
			while (stack.Count > 0)
			{
				Block key = stack.Pop();
				foreach (Block item7 in cfg.Frontier[key])
				{
					if (hashSet3.Add(item7))
					{
						PhiNode phiNode = new PhiNode(new Var(var2.Class, var2.Reg, 0)
						{
							Bits = var2.Bits
						}, var2);
						item7.Phis.Add(phiNode);
						if (!dictionary2.TryGetValue(item7, out var value2))
						{
							value2 = (dictionary2[item7] = new Dictionary<Var, PhiNode>());
						}
						value2[var2] = phiNode;
						if (hashSet4.Add(item7))
						{
							stack.Push(item7);
						}
					}
				}
			}
		}
		Dictionary<Var, Stack<Var>> stacks = new Dictionary<Var, Stack<Var>>();
		Dictionary<Var, int> versions = new Dictionary<Var, int>();
		fn.EntryVars.Clear();
		Stack<(Block, int, List<Var>)> stack2 = new Stack<(Block, int, List<Var>)>();
		List<Var> list = new List<Var>();
		Enter(fn.Entry, list);
		stack2.Push((fn.Entry, 0, list));
		while (stack2.Count > 0)
		{
			(Block, int, List<Var>) tuple = stack2.Pop();
			Block item = tuple.Item1;
			int item2 = tuple.Item2;
			List<Var> item3 = tuple.Item3;
			List<Block> list2 = cfg.DomChildren[item];
			if (item2 < list2.Count)
			{
				stack2.Push((item, item2 + 1, item3));
				Block block = list2[item2];
				List<Var> list3 = new List<Var>();
				Enter(block, list3);
				stack2.Push((block, 0, list3));
				continue;
			}
			foreach (Var item8 in item3)
			{
				stacks[item8].Pop();
			}
		}
		foreach (Stmt item9 in fn.Blocks.SelectMany((Block b) => b.Stmts))
		{
			if (item9.Block == null)
			{
				Block block2 = (item9.Block = null);
			}
		}
		foreach (Block block4 in fn.Blocks)
		{
			foreach (Stmt stmt2 in block4.Stmts)
			{
				stmt2.Block = block4;
			}
		}
		Var Current(Var arch)
		{
			if (stacks.TryGetValue(arch, out Stack<Var> value3) && value3.Count > 0)
			{
				return value3.Peek();
			}
			if (!fn.EntryVars.TryGetValue((arch.Class, arch.Reg), out Var value4))
			{
				value4 = new Var(arch.Class, arch.Reg, 0)
				{
					Bits = arch.Bits
				};
				fn.EntryVars[(arch.Class, arch.Reg)] = value4;
			}
			return value4;
		}
		void Enter(Block b, List<Var> pushed)
		{
			foreach (PhiNode phi in b.Phis)
			{
				Var var3 = NewVersion(phi.Arch);
				var3.PhiDef = phi;
				phi.Dst = var3;
				Push(phi.Arch, var3);
				pushed.Add(phi.Arch);
			}
			foreach (Stmt stmt3 in b.Stmts)
			{
				stmt3.MapExprs(Rewrite);
				if (!(stmt3 is Assign assign))
				{
					if (!(stmt3 is CallStmt callStmt))
					{
						if (stmt3 is AsmStmt asmStmt)
						{
							for (int i = 0; i < asmStmt.Writes.Count; i++)
							{
								Var var4 = asmStmt.Writes[i];
								Var var5 = NewVersion(var4);
								var5.Def = asmStmt;
								asmStmt.Writes[i] = var5;
								Push(var4, var5);
								pushed.Add(var4);
							}
						}
					}
					else
					{
						for (int j = 0; j < callStmt.Outputs.Count; j++)
						{
							Var var6 = callStmt.Outputs[j];
							Var var7 = NewVersion(var6);
							var7.Def = callStmt;
							callStmt.Outputs[j] = var7;
							Push(var6, var7);
							pushed.Add(var6);
						}
					}
				}
				else
				{
					Var dst = assign.Dst;
					Var var8 = NewVersion(dst);
					var8.Def = assign;
					assign.Dst = var8;
					Push(dst, var8);
					pushed.Add(dst);
				}
			}
			foreach (Block succ in b.Succs)
			{
				foreach (PhiNode phi2 in succ.Phis)
				{
					phi2.Inputs[b] = new VarRef(Current(phi2.Arch));
				}
			}
		}
		Var NewVersion(Var arch)
		{
			int num = versions.GetValueOrDefault(arch) + 1;
			versions[arch] = num;
			return new Var(arch.Class, arch.Reg, num)
			{
				Bits = arch.Bits
			};
		}
		void Push(Var arch, Var version)
		{
			if (!stacks.TryGetValue(arch, out Stack<Var> value3))
			{
				value3 = (stacks[arch] = new Stack<Var>());
			}
			value3.Push(version);
		}
		Expr Rewrite(Expr e)
		{
			return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !varRef.Var.IsArch) ? n : new VarRef(Current(varRef.Var)));
		}
	}
}
