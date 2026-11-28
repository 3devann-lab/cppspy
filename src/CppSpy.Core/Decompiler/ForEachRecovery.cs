using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public static class ForEachRecovery
{
	public static void Run(List<Node> nodes, LoweringContext ctx)
	{
		for (int i = 0; i < nodes.Count; i++)
		{
			Node node = nodes[i];
			if (!(node is IfNode ifNode))
			{
				if (!(node is WhileNode whileNode))
				{
					if (!(node is DoWhileNode doWhileNode))
					{
						if (!(node is ForNode forNode))
						{
							if (!(node is ForEachNode forEachNode))
							{
								if (node is SwitchNode switchNode)
								{
									foreach (SwitchCase @case in switchNode.Cases)
									{
										Run(@case.Body, ctx);
									}
									if (switchNode.Default != null)
									{
										Run(switchNode.Default, ctx);
									}
								}
							}
							else
							{
								Run(forEachNode.Body, ctx);
							}
						}
						else
						{
							Run(forNode.Body, ctx);
						}
					}
					else
					{
						Run(doWhileNode.Body, ctx);
					}
				}
				else
				{
					Run(whileNode.Body, ctx);
				}
			}
			else
			{
				Run(ifNode.Then, ctx);
				if (ifNode.Else != null)
				{
					Run(ifNode.Else, ctx);
				}
			}
			if (nodes[i] is WhileNode loop && TryRecover(nodes, i, loop, ctx))
			{
				i = Math.Max(-1, i - 1);
			}
		}
	}

	private static Expr PeelBool(Expr e)
	{
		while (true)
		{
			if (!(e is Trunc trunc))
			{
				if (!(e is Ext ext))
				{
					if (e is Bin bin)
					{
						if (bin.Op != BinOp.And || !(bin.B is Const obj) || obj.Value != 1)
						{
							break;
						}
						e = bin.A;
					}
					else
					{
						if (!(e is Cmp { Cc: Cc.Ne, B: Const { Value: 0L } } cmp))
						{
							break;
						}
						e = cmp.A;
					}
				}
				else
				{
					e = ext.A;
				}
			}
			else
			{
				e = trunc.A;
			}
		}
		return e;
	}

	private static Var? ReceiverVar(Expr e)
	{
		if (!(e is VarRef varRef))
		{
			if (e is AddrOf { Inner: VarRef inner })
			{
				return inner.Var;
			}
			return null;
		}
		return varRef.Var;
	}

	private static string? MethodName(LoweringContext ctx, CallExpr ce)
	{
		CallTarget target = ce.Target;
		if (!(target is ManagedTarget managedTarget))
		{
			if (target is VirtualTarget virtualTarget)
			{
				return ctx.P.Methods[virtualTarget.MethodIndex].Name;
			}
			return null;
		}
		return ctx.P.Methods[managedTarget.MethodIndex].Name;
	}

	private static bool TryRecover(List<Node> nodes, int at, WhileNode loop, LoweringContext ctx)
	{
		Var var;
		Var dst;
		bool flag;
		if ((object)loop.Cond != null && PeelBool(loop.Cond) is CallExpr callExpr)
		{
			List<Expr> args = callExpr.Args;
			if (args != null && args.Count >= 1 && !(MethodName(ctx, callExpr) != "MoveNext"))
			{
				var = ReceiverVar(callExpr.Args[0]);
				if (var != null)
				{
					if (loop.Body.Count != 0 && loop.Body[0] is StmtNode { Stmt: Assign stmt })
					{
						dst = stmt.Dst;
						Expr value = stmt.Value;
						Expr expr = value;
						if (expr is CallExpr callExpr2)
						{
							args = callExpr2.Args;
							if (args != null && args.Count >= 1 && MethodName(ctx, callExpr2) == "get_Current" && ReceiverVar(callExpr2.Args[0]) == var)
							{
								flag = true;
								goto IL_0136;
							}
						}
						else if (expr is FieldAccess fieldAccess)
						{
							Expr e = fieldAccess.Object;
							if (ReceiverVar(e) == var && IsCurrentField(ctx, fieldAccess.FieldIndex))
							{
								flag = true;
								goto IL_0136;
							}
						}
						flag = false;
						goto IL_0136;
					}
					return false;
				}
			}
		}
		return false;
		IL_03b0:
		List<Node> list = loop.Body.Skip(1).ToList();
		HashSet<Var> hashSet;
		StripDisposeCalls(list, ctx, hashSet);
		List<int> list2;
		foreach (int item2 in list2.OrderByDescending((int x) => x))
		{
			nodes.RemoveAt(item2);
		}
		int index = nodes.IndexOf(loop);
		Expr expr2;
		nodes[index] = new ForEachNode(dst, expr2, list);
		return true;
		IL_0393:
		bool flag2;
		flag = flag2;
		goto IL_0397;
		IL_0136:
		if (!flag)
		{
			return false;
		}
		hashSet = new HashSet<Var> { var };
		expr2 = null;
		list2 = new List<int>();
		for (int num = at - 1; num >= 0 && (object)expr2 == null && nodes[num] is StmtNode stmtNode2; num--)
		{
			Stmt stmt2 = stmtNode2.Stmt;
			Stmt stmt3 = stmt2;
			if (stmt3 is Assign assign)
			{
				Var dst2 = assign.Dst;
				Expr expr = assign.Value;
				if (expr is CallExpr callExpr3)
				{
					List<Expr> args = callExpr3.Args;
					if (args != null && args.Count >= 1 && hashSet.Contains(dst2) && MethodName(ctx, callExpr3) == "GetEnumerator")
					{
						expr2 = ((callExpr3.Args[0] is AddrOf addrOf) ? addrOf.Inner : callExpr3.Args[0]);
						list2.Add(num);
						continue;
					}
				}
				else if (expr is VarRef varRef)
				{
					Var item = dst2;
					if (hashSet.Contains(item))
					{
						hashSet.Add(varRef.Var);
						list2.Add(num);
						continue;
					}
				}
			}
			else if (stmt3 is StoreStmt { IsLValue: not false, Address: VarRef address, Value: VarRef value2 } && hashSet.Contains(address.Var))
			{
				hashSet.Add(value2.Var);
				list2.Add(num);
				continue;
			}
			if (StatementMentions(stmt2, hashSet))
			{
				return false;
			}
		}
		if ((object)expr2 == null)
		{
			return false;
		}
		int num2 = at + 1;
		if (num2 < nodes.Count && IsDispose(nodes[num2], ctx, hashSet))
		{
			list2.Add(num2);
			goto IL_03b0;
		}
		flag = num2 < nodes.Count;
		Node n = default(Node);
		if (flag)
		{
			if (nodes[num2] is IfNode ifNode)
			{
				List<Node> list3 = ifNode.Else;
				if (list3 == null || list3.Count == 0)
				{
					List<Node> then = ifNode.Then;
					if (then != null && then.Count == 1)
					{
						n = then[0];
						flag2 = true;
						goto IL_0393;
					}
				}
			}
			flag2 = false;
			goto IL_0393;
		}
		goto IL_0397;
		IL_0397:
		if (flag && IsDispose(n, ctx, hashSet))
		{
			list2.Add(num2);
		}
		goto IL_03b0;
	}

	private static void StripDisposeCalls(List<Node> nodes, LoweringContext ctx, HashSet<Var> aliases)
	{
		for (int num = nodes.Count - 1; num >= 0; num--)
		{
			Node node = nodes[num];
			if (!IsDispose(node, ctx, aliases))
			{
				if (node is IfNode ifNode)
				{
					List<Node> list = ifNode.Else;
					if (list == null || list.Count == 0)
					{
						List<Node> then = ifNode.Then;
						if (then != null && then.Count == 1)
						{
							Node n = then[0];
							if (IsDispose(n, ctx, aliases))
							{
								nodes.RemoveAt(num);
								continue;
							}
						}
					}
					StripDisposeCalls(ifNode.Then, ctx, aliases);
					if (ifNode.Else != null)
					{
						StripDisposeCalls(ifNode.Else, ctx, aliases);
					}
				}
				else if (!(node is WhileNode whileNode))
				{
					if (!(node is DoWhileNode doWhileNode))
					{
						if (!(node is ForNode forNode))
						{
							if (!(node is ForEachNode forEachNode))
							{
								if (!(node is SwitchNode switchNode))
								{
									continue;
								}
								foreach (SwitchCase @case in switchNode.Cases)
								{
									StripDisposeCalls(@case.Body, ctx, aliases);
								}
								if (switchNode.Default != null)
								{
									StripDisposeCalls(switchNode.Default, ctx, aliases);
								}
							}
							else
							{
								StripDisposeCalls(forEachNode.Body, ctx, aliases);
							}
						}
						else
						{
							StripDisposeCalls(forNode.Body, ctx, aliases);
						}
					}
					else
					{
						StripDisposeCalls(doWhileNode.Body, ctx, aliases);
					}
				}
				else
				{
					StripDisposeCalls(whileNode.Body, ctx, aliases);
				}
			}
			else
			{
				nodes.RemoveAt(num);
			}
		}
	}

	private static bool IsCurrentField(LoweringContext ctx, int fieldIndex)
	{
		if (fieldIndex < 0 || fieldIndex >= ctx.P.Meta.Fields.Length)
		{
			return false;
		}
		switch (ctx.P.Meta.GetString(ctx.P.Meta.Fields[fieldIndex].NameIndex))
		{
		case "_current":
		case "current":
		case "m_Current":
		case "Current":
		case "curr":
			return true;
		default:
			return false;
		}
	}

	private static bool IsDispose(Node n, LoweringContext ctx, HashSet<Var> aliases)
	{
		if (n is StmtNode { Stmt: ExprStmt { Value: CallExpr value } })
		{
			List<Expr> args = value.Args;
			if (args != null && args.Count >= 1 && MethodName(ctx, value) == "Dispose")
			{
				Var var = ReceiverVar(value.Args[0]);
				if (var != null)
				{
					return aliases.Contains(var);
				}
			}
		}
		return false;
	}

	private static bool StatementMentions(Stmt s, HashSet<Var> vars)
	{
		bool found = false;
		foreach (Expr item in s.Operands())
		{
			ExprUtil.Visit(item, delegate(Expr n)
			{
				if (n is VarRef varRef && vars.Contains(varRef.Var))
				{
					found = true;
				}
			});
		}
		return found;
	}
}
