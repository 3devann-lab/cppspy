using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public sealed class Structurer
{
	private sealed class Ctx
	{
		public Block? BreakTo;

		public Block? ContinueTo;

		public HashSet<Block>? LoopBody;
	}

	private readonly IrFunction _fn;

	private readonly Cfg _cfg;

	private readonly Dictionary<Block, Block?> _ipdom;

	private readonly Dictionary<Block, HashSet<Block>> _loops;

	private readonly HashSet<Block> _emitted = new HashSet<Block>();

	private readonly HashSet<Block> _labelsUsed = new HashSet<Block>();

	private readonly Queue<Block> _pending = new Queue<Block>();

	public Structurer(IrFunction fn)
	{
		_fn = fn;
		_cfg = new Cfg(fn);
		_ipdom = _cfg.PostDominators();
		_loops = _cfg.Loops();
	}

	public List<Node> Run()
	{
		List<Node> list = Seq(_fn.Entry, null, new Ctx());
		while (_pending.Count > 0)
		{
			Block block = _pending.Dequeue();
			if (!_emitted.Contains(block))
			{
				list.AddRange(Seq(block, null, new Ctx()));
			}
		}
		Cleanup(list);
		RemoveUnusedLabels(list);
		return list;
	}

	private List<Node> Seq(Block start, Block? stop, Ctx ctx)
	{
		List<Node> list = new List<Node>();
		Block block = start;
		int num = 0;
		while (block != null && num++ < 100000 && block != stop)
		{
			if (block == ctx.ContinueTo)
			{
				list.Add(new ContinueNode());
				break;
			}
			if (block == ctx.BreakTo)
			{
				list.Add(new BreakNode());
				break;
			}
			if (_emitted.Contains(block))
			{
				if (IsTinyTerminal(block))
				{
					EmitStatements(block, list, label: false);
					EmitTerminal(block, list);
				}
				else
				{
					list.Add(new GotoNode(block));
					_labelsUsed.Add(block);
				}
				break;
			}
			if (_loops.ContainsKey(block))
			{
				var (item, block2) = Loop(block, ctx);
				list.Add(item);
				block = block2;
				continue;
			}
			_emitted.Add(block);
			EmitStatements(block, list, label: true);
			Terminator term = block.Term;
			if (!(term is Jump jump))
			{
				if (!(term is CondJump cj))
				{
					if (term is SwitchJump sw)
					{
						block = Switch(block, sw, stop, ctx, list);
						continue;
					}
					EmitTerminal(block, list);
					block = null;
				}
				else
				{
					block = Branch(block, cj, stop, ctx, list);
				}
			}
			else
			{
				block = jump.Target;
			}
		}
		return list;
	}

	private void EmitStatements(Block b, List<Node> list, bool label)
	{
		if (label)
		{
			list.Add(new LabelNode(b));
		}
		foreach (Stmt stmt in b.Stmts)
		{
			if (!(stmt is Terminator))
			{
				list.Add(new StmtNode(stmt));
			}
		}
	}

	private static void EmitTerminal(Block b, List<Node> list)
	{
		Terminator term = b.Term;
		if (!(term is Return obj))
		{
			if (!(term is ThrowStmt throwStmt))
			{
				if (!(term is IndirectJump))
				{
					if (term is Unreachable { Reason: not null } unreachable && !unreachable.Reason.StartsWith("call does not return", StringComparison.Ordinal))
					{
						list.Add(new CommentNode(unreachable.Reason));
					}
				}
				else
				{
					list.Add(new CommentNode("unresolved indirect jump"));
				}
			}
			else
			{
				list.Add(new ThrowNode(throwStmt.Exception));
			}
		}
		else
		{
			list.Add(new ReturnNode(obj.Value));
		}
	}

	private static bool IsTinyTerminal(Block b)
	{
		Terminator term = b.Term;
		bool flag = ((term is Return || term is ThrowStmt || term is Unreachable) ? true : false);
		if (flag && b.Stmts.Count <= 4)
		{
			return b.Phis.Count == 0;
		}
		return false;
	}

	private Block? Branch(Block b, CondJump cj, Block? stop, Ctx ctx, List<Node> list)
	{
		Block ifTrue = cj.IfTrue;
		Block ifFalse = cj.IfFalse;
		_ipdom.TryGetValue(b, out Block join);
		if (join != null && ctx.LoopBody != null && !ctx.LoopBody.Contains(join))
		{
			join = null;
		}
		if (join != null && _emitted.Contains(join))
		{
			join = null;
		}
		Expr expr = Simplify.Fold(new BoolNot(cj.Cond));
		Block target = ifFalse;
		Block target2 = ifTrue;
		List<Node> list2 = Body(target);
		List<Node> list3 = Body(target2);
		bool flag = EndsFlow(list2);
		bool flag2 = EndsFlow(list3);
		if (list2.Count == 0 && list3.Count > 0)
		{
			List<Node> list4 = list3;
			list3 = list2;
			list2 = list4;
			bool num = flag2;
			flag2 = flag;
			flag = num;
			expr = Simplify.Fold(new BoolNot(expr));
		}
		if (list3.Count == 0)
		{
			list.Add(new IfNode(expr, list2, null));
		}
		else if (flag)
		{
			list.Add(new IfNode(expr, list2, null));
			list.AddRange(list3);
		}
		else if (flag2 && !flag)
		{
			list.Add(new IfNode(Simplify.Fold(new BoolNot(expr)), list3, null));
			list.AddRange(list2);
		}
		else
		{
			list.Add(new IfNode(expr, list2, list3));
		}
		return join;
		List<Node> Body(Block block)
		{
			if (block == join)
			{
				return new List<Node>();
			}
			return Seq(block, join ?? stop, ctx);
		}
	}

	private static bool EndsFlow(List<Node> nodes)
	{
		bool flag = nodes.Count > 0;
		if (flag)
		{
			Node node = nodes[nodes.Count - 1];
			bool flag2 = ((node is ReturnNode || node is ThrowNode || node is BreakNode || node is ContinueNode || node is GotoNode) ? true : false);
			flag = flag2;
		}
		return flag;
	}

	private (Node Loop, Block? Follow) Loop(Block header, Ctx outer)
	{
		HashSet<Block> hashSet = _loops[header];
		List<Block> list = new List<Block>();
		foreach (Block item in hashSet)
		{
			foreach (Block succ in item.Succs)
			{
				if (!hashSet.Contains(succ) && !list.Contains(succ))
				{
					list.Add(succ);
				}
			}
		}
		Block block = list.OrderBy((Block e) => e.Rpo).FirstOrDefault();
		Ctx ctx = new Ctx
		{
			BreakTo = block,
			ContinueTo = header,
			LoopBody = hashSet
		};
		if (header.Term is CondJump condJump && hashSet.Contains(condJump.IfTrue) != hashSet.Contains(condJump.IfFalse) && header.Stmts.Count((Stmt s) => !(s is Terminator)) == 0)
		{
			bool num = hashSet.Contains(condJump.IfTrue);
			Block start = (num ? condJump.IfTrue : condJump.IfFalse);
			Block block2 = (num ? condJump.IfFalse : condJump.IfTrue);
			Expr cond = (num ? condJump.Cond : Simplify.Fold(new BoolNot(condJump.Cond)));
			_emitted.Add(header);
			ctx.BreakTo = block2;
			List<Node> body = Seq(start, header, ctx);
			return (Loop: new WhileNode(cond, body), Follow: block2);
		}
		_emitted.Add(header);
		List<Node> list2 = new List<Node>();
		EmitStatements(header, list2, label: false);
		Terminator term = header.Term;
		if (!(term is Jump jump))
		{
			if (!(term is CondJump cj))
			{
				if (term is SwitchJump sw)
				{
					List<Node> list3 = new List<Node>();
					Block block3 = Switch(header, sw, header, ctx, list3);
					list2.AddRange(list3);
					if (block3 != null && block3 != header)
					{
						list2.AddRange(Seq(block3, header, ctx));
					}
				}
				else
				{
					EmitTerminal(header, list2);
				}
			}
			else
			{
				List<Node> list4 = new List<Node>();
				Block block4 = Branch(header, cj, header, ctx, list4);
				list2.AddRange(list4);
				if (block4 != null && block4 != header)
				{
					list2.AddRange(Seq(block4, header, ctx));
				}
			}
		}
		else
		{
			list2.AddRange(Seq(jump.Target, header, ctx));
		}
		return (Loop: new WhileNode(null, list2), Follow: block);
	}

	private Block? Switch(Block b, SwitchJump sw, Block? stop, Ctx ctx, List<Node> list)
	{
		_ipdom.TryGetValue(b, out Block value);
		if (value != null && (_emitted.Contains(value) || (ctx.LoopBody != null && !ctx.LoopBody.Contains(value))))
		{
			value = null;
		}
		Ctx ctx2 = new Ctx
		{
			BreakTo = value,
			ContinueTo = ctx.ContinueTo,
			LoopBody = ctx.LoopBody
		};
		List<(Block, List<long>)> list2 = new List<(Block, List<long>)>();
		for (int i = 0; i < sw.Cases.Count; i++)
		{
			Block target = sw.Cases[i];
			if (target != sw.Default)
			{
				(Block, List<long>) tuple = list2.FirstOrDefault<(Block, List<long>)>(((Block Target, List<long> Values) x) => x.Target == target);
				if (tuple.Item2 == null)
				{
					list2.Add((target, new List<long> { i }));
				}
				else
				{
					tuple.Item2.Add(i);
				}
			}
		}
		List<SwitchCase> list3 = new List<SwitchCase>();
		foreach (var item3 in list2)
		{
			Block item = item3.Item1;
			List<long> item2 = item3.Item2;
			List<Node> list4 = ((item == value) ? new List<Node>() : Seq(item, value ?? stop, ctx2));
			if (!EndsFlow(list4))
			{
				list4.Add(new BreakNode());
			}
			list3.Add(new SwitchCase(item2, list4));
		}
		List<Node> list5 = null;
		if (sw.Default != value)
		{
			list5 = Seq(sw.Default, value ?? stop, ctx2);
			if (!EndsFlow(list5))
			{
				list5.Add(new BreakNode());
			}
		}
		list.Add(new SwitchNode(sw.Value, list3, list5));
		return value;
	}

	private static void Cleanup(List<Node> nodes)
	{
		for (int i = 0; i < nodes.Count; i++)
		{
			Node node = nodes[i];
			if (!(node is IfNode ifNode))
			{
				if (!(node is WhileNode whileNode))
				{
					if (!(node is SwitchNode switchNode))
					{
						continue;
					}
					foreach (SwitchCase @case in switchNode.Cases)
					{
						Cleanup(@case.Body);
					}
					if (switchNode.Default != null)
					{
						Cleanup(switchNode.Default);
					}
					continue;
				}
				Cleanup(whileNode.Body);
				TrimTrailingContinue(whileNode.Body);
				if ((object)whileNode.Cond == null && whileNode.Body.Count > 0)
				{
					List<Node> body = whileNode.Body;
					if (body[body.Count - 1] is IfNode { Else: null } ifNode2 && ifNode2.Then.Count == 1 && ifNode2.Then[0] is BreakNode && !ContainsLoopControl(whileNode.Body.Take(whileNode.Body.Count - 1)))
					{
						nodes[i] = new DoWhileNode(whileNode.Body.Take(whileNode.Body.Count - 1).ToList(), Simplify.Fold(new BoolNot(ifNode2.Cond)));
					}
				}
			}
			else
			{
				Cleanup(ifNode.Then);
				if (ifNode.Else != null)
				{
					Cleanup(ifNode.Else);
				}
			}
		}
		for (int j = 1; j < nodes.Count; j++)
		{
			if (!(nodes[j] is WhileNode whileNode2))
			{
				continue;
			}
			Expr cond = whileNode2.Cond;
			if ((object)cond != null && whileNode2.Body.Count >= 2 && nodes[j - 1] is StmtNode { Stmt: Assign stmt })
			{
				List<Node> body2 = whileNode2.Body;
				if (body2[body2.Count - 1] is StmtNode { Stmt: Assign stmt2 } && stmt2.Dst == stmt.Dst && !ContainsLoopControl(whileNode2.Body.Take(whileNode2.Body.Count - 1), considerContinue: true) && MentionsVar(cond, stmt.Dst))
				{
					List<Node> body3 = whileNode2.Body.Take(whileNode2.Body.Count - 1).ToList();
					int index = j - 1;
					List<Node> init = new List<Node> { nodes[j - 1] };
					List<Node> list = new List<Node>();
					List<Node> body4 = whileNode2.Body;
					list.Add(body4[body4.Count - 1]);
					nodes[index] = new ForNode(init, cond, list, body3);
					nodes.RemoveAt(j);
					j--;
				}
			}
		}
	}

	private static bool MentionsVar(Expr e, Var v)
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

	private static bool ContainsLoopControl(IEnumerable<Node> nodes, bool considerContinue = false)
	{
		foreach (Node node in nodes)
		{
			if (!(node is BreakNode))
			{
				if (!(node is ContinueNode))
				{
					if (!(node is IfNode ifNode))
					{
						if (node is SwitchNode)
						{
						}
					}
					else if (ContainsLoopControl(ifNode.Then, considerContinue) || (ifNode.Else != null && ContainsLoopControl(ifNode.Else, considerContinue)))
					{
						return true;
					}
				}
				else if (considerContinue)
				{
					return true;
				}
				continue;
			}
			return true;
		}
		return false;
	}

	private static void TrimTrailingContinue(List<Node> body)
	{
		if (body.Count == 0)
		{
			return;
		}
		Node node = body[body.Count - 1];
		if (!(node is ContinueNode))
		{
			if (node is IfNode ifNode)
			{
				TrimTrailingContinue(ifNode.Then);
				if (ifNode.Else != null)
				{
					TrimTrailingContinue(ifNode.Else);
				}
			}
		}
		else
		{
			body.RemoveAt(body.Count - 1);
			TrimTrailingContinue(body);
		}
	}

	private void RemoveUnusedLabels(List<Node> nodes)
	{
		for (int num = nodes.Count - 1; num >= 0; num--)
		{
			Node node = nodes[num];
			if (!(node is LabelNode labelNode))
			{
				if (!(node is IfNode ifNode))
				{
					if (!(node is WhileNode whileNode))
					{
						if (!(node is DoWhileNode doWhileNode))
						{
							if (!(node is ForNode forNode))
							{
								if (node is SwitchNode switchNode)
								{
									foreach (SwitchCase @case in switchNode.Cases)
									{
										RemoveUnusedLabels(@case.Body);
									}
									if (switchNode.Default != null)
									{
										RemoveUnusedLabels(switchNode.Default);
									}
								}
							}
							else
							{
								RemoveUnusedLabels(forNode.Body);
							}
						}
						else
						{
							RemoveUnusedLabels(doWhileNode.Body);
						}
					}
					else
					{
						RemoveUnusedLabels(whileNode.Body);
					}
				}
				else
				{
					RemoveUnusedLabels(ifNode.Then);
					if (ifNode.Else != null)
					{
						RemoveUnusedLabels(ifNode.Else);
					}
				}
			}
			else if (!_labelsUsed.Contains(labelNode.Target))
			{
				nodes.RemoveAt(num);
			}
		}
	}
}
