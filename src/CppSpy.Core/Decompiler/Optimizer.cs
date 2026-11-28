using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace CppSpy.Core.Decompiler;

public sealed class Optimizer
{
	private readonly IrFunction _fn;

	private static int _flagPhiId;

	public Optimizer(IrFunction fn)
	{
		_fn = fn;
	}

	public void Run()
	{
		for (int i = 0; i < 24; i++)
		{
			if (!(FoldAll() | Propagate() | RemoveDead()))
			{
				break;
			}
		}
	}

	private void UpdateFloatWidths()
	{
		for (int i = 0; i < 3; i++)
		{
			bool flag = false;
			foreach (Block block in _fn.Blocks)
			{
				foreach (PhiNode phi in block.Phis)
				{
					if (phi.Dst.Class == RegClass.Float)
					{
						int num = phi.Inputs.Values.Select((Expr expr) => (!(expr is VarRef varRef2)) ? expr.Bits : varRef2.Var.Bits).DefaultIfEmpty(64).Max();
						if (phi.Dst.Bits != num)
						{
							phi.Dst.Bits = num;
							flag = true;
						}
					}
				}
				foreach (Stmt stmt in block.Stmts)
				{
					if (!(stmt is Assign assign))
					{
						continue;
					}
					Var dst = assign.Dst;
					if (dst != null && dst.Class == RegClass.Float)
					{
						int num2 = ((assign.Value is VarRef varRef) ? varRef.Var.Bits : ((assign.Value is Trunc trunc) ? trunc.Width : assign.Value.Bits));
						bool flag2 = ((num2 == 32 || num2 == 64 || num2 == 128) ? true : false);
						if (flag2 && assign.Dst.Bits != num2)
						{
							assign.Dst.Bits = num2;
							flag = true;
						}
					}
				}
			}
			if (!flag)
			{
				break;
			}
		}
	}

	private bool ScalarizePacks()
	{
		Dictionary<Var, Pack> map = new Dictionary<Var, Pack>();
		Pack pack = default(Pack);
		Var dst = default(Var);
		Expr value;
		foreach (Block block in _fn.Blocks)
		{
			for (int num = 0; num < block.Stmts.Count; num++)
			{
				Assign assign = block.Stmts[num] as Assign;
				bool flag;
				if (assign != null)
				{
					pack = assign.Value as Pack;
					if ((object)pack != null)
					{
						dst = assign.Dst;
						if (dst != null)
						{
							RegClass regClass = dst.Class;
							if (regClass <= RegClass.Float)
							{
								flag = true;
								goto IL_0082;
							}
						}
					}
				}
				flag = false;
				goto IL_0082;
				IL_0082:
				if (flag && assign.Dst.PhiDef == null && !assign.Dst.IsMutable)
				{
					if (pack.Lanes.All((Expr l) => l is VarRef))
					{
						map[dst] = pack;
					}
					else
					{
						List<Expr> list = new List<Expr>();
						List<Stmt> list2 = new List<Stmt>();
						for (int num2 = 0; num2 < pack.Lanes.Count; num2++)
						{
							value = pack.Lanes[num2];
							if ((value is VarRef || value is FConst) ? true : false)
							{
								list.Add(pack.Lanes[num2]);
								continue;
							}
							Var var = new Var(RegClass.Float, dst.Reg, 10000 + dst.Version * 8 + num2)
							{
								Bits = 32
							};
							Assign item = (Assign)(var.Def = new Assign(var, pack.Lanes[num2])
							{
								Addr = assign.Addr,
								Block = block
							});
							list2.Add(item);
							list.Add(new VarRef(var));
						}
						map[dst] = new Pack(list);
						block.Stmts.RemoveAt(num);
						block.Stmts.InsertRange(num, list2);
						num += list2.Count - 1;
					}
				}
			}
		}
		foreach (Block block2 in _fn.Blocks)
		{
			foreach (PhiNode item2 in block2.Phis.ToList())
			{
				RegClass regClass = item2.Dst.Class;
				bool flag = regClass <= RegClass.Float;
				if (!flag || item2.Dst.IsMutable || map.ContainsKey(item2.Dst))
				{
					continue;
				}
				int num3 = 0;
				bool flag2 = true;
				bool flag3 = false;
				Block key;
				foreach (KeyValuePair<Block, Expr> input in item2.Inputs)
				{
					input.Deconstruct(out key, out value);
					Expr expr = value;
					if (!(expr is VarRef varRef) || varRef.Var != item2.Dst)
					{
						Pack value2;
						Pack pack2 = (expr as Pack) ?? ((expr is VarRef varRef2 && map.TryGetValue(varRef2.Var, out value2)) ? value2 : null);
						if ((object)pack2 != null)
						{
							num3 = Math.Max(num3, pack2.Lanes.Count);
							flag3 = true;
						}
						else if (!(expr is Undef) && !IsScalarFloat(expr))
						{
							flag2 = false;
							break;
						}
					}
				}
				if (!flag2 || !flag3 || num3 < 1)
				{
					continue;
				}
				List<Var> list3 = new List<Var>();
				List<PhiNode> list4 = new List<PhiNode>();
				for (int num4 = 0; num4 < num3; num4++)
				{
					Var var2 = new Var(RegClass.Float, item2.Dst.Reg, 20000 + item2.Dst.Version * 8 + num4)
					{
						Bits = 32
					};
					list3.Add(var2);
					list4.Add(new PhiNode(var2, item2.Arch));
				}
				map[item2.Dst] = new Pack(((IEnumerable<Var>)list3).Select((Func<Var, Expr>)((Var v) => new VarRef(v))).ToList());
				foreach (KeyValuePair<Block, Expr> input2 in item2.Inputs)
				{
					input2.Deconstruct(out key, out value);
					Block key2 = key;
					Expr expr2 = value;
					for (int num5 = 0; num5 < num3; num5++)
					{
						Pack value4;
						Expr value3 = ((expr2 is VarRef varRef3 && varRef3.Var == item2.Dst) ? new VarRef(list3[num5]) : ((expr2 is Pack pack3) ? ((num5 < pack3.Lanes.Count) ? pack3.Lanes[num5] : new FConst(0.0, IsDouble: false)) : ((expr2 is VarRef varRef4 && map.TryGetValue(varRef4.Var, out value4)) ? ((num5 < value4.Lanes.Count) ? value4.Lanes[num5] : new FConst(0.0, IsDouble: false)) : ((!(expr2 is Undef)) ? ((num5 == 0) ? expr2 : new FConst(0.0, IsDouble: false)) : new Undef()))));
						list4[num5].Inputs[key2] = value3;
					}
				}
				block2.Phis.Remove(item2);
				block2.Phis.AddRange(list4);
			}
		}
		if (map.Count == 0)
		{
			return false;
		}
		foreach (Block block3 in _fn.Blocks)
		{
			foreach (Stmt stmt2 in block3.Stmts)
			{
				if (stmt2 is Assign assign2)
				{
					_ = assign2.Value is Pack;
				}
				stmt2.MapExprs(Apply);
			}
			foreach (PhiNode phi in block3.Phis)
			{
				foreach (Block item3 in phi.Inputs.Keys.ToList())
				{
					phi.Inputs[item3] = Apply(phi.Inputs[item3]);
				}
			}
		}
		return true;
		Expr Apply(Expr e)
		{
			Pack value5;
			return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef5) || !map.TryGetValue(varRef5.Var, out value5)) ? n : value5);
		}
	}

	private static bool WideFloatLoad(Expr e)
	{
		if (e is Load load)
		{
			if (load.IsFloat)
			{
				int bytes = load.Bytes;
				if (bytes == 8 || bytes == 16)
				{
					return true;
				}
			}
		}
		else if (e is Select obj)
		{
			Expr ifTrue = obj.IfTrue;
			Expr ifFalse = obj.IfFalse;
			return WideFloatLoad(ifTrue) && WideFloatLoad(ifFalse) && SplitWide(ifTrue)?.Bits == SplitWide(ifFalse)?.Bits;
		}
		return false;
	}

	private static Expr? SplitWide(Expr e)
	{
		if (e is Load load)
		{
			if (load.IsFloat)
			{
				int bytes = load.Bytes;
				if (bytes == 8 || bytes == 16)
				{
					List<Expr> list = new List<Expr>();
					for (int i = 0; i < load.Bytes / 4; i++)
					{
						list.Add(new Load((i == 0) ? load.Addr : new Bin(BinOp.Add, load.Addr, new Const(4 * i)), 4, Signed: false, IsFloat: true));
					}
					return new Pack(list);
				}
			}
		}
		else
		{
			Select obj = e as Select;
			if ((object)obj != null)
			{
				Expr ifTrue = obj.IfTrue;
				Expr ifFalse = obj.IfFalse;
				if (SplitWide(ifTrue) is Pack pack)
				{
					Expr expr = SplitWide(ifFalse);
					Pack pack2 = expr as Pack;
					if ((object)pack2 != null && pack.Lanes.Count == pack2.Lanes.Count)
					{
						return new Pack(((IEnumerable<Expr>)pack.Lanes).Select((Func<Expr, int, Expr>)((Expr l, int index) => new Select(obj.Cond, l, pack2.Lanes[index]))).ToList());
					}
				}
			}
		}
		return null;
	}

	private bool SplitVectorLoads()
	{
		Dictionary<Var, Assign> cands = new Dictionary<Var, Assign>();
		foreach (Block block in _fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				if (!(stmt is Assign assign))
				{
					continue;
				}
				Var dst = assign.Dst;
				if (dst != null && dst.Class == RegClass.Float && !dst.IsMutable && dst.PhiDef == null)
				{
					Expr value = assign.Value;
					if (WideFloatLoad(value))
					{
						cands[dst] = assign;
					}
				}
			}
		}
		if (cands.Count == 0)
		{
			return false;
		}
		HashSet<Var> laneUsed = new HashSet<Var>();
		HashSet<Var> bad = new HashSet<Var>();
		foreach (Block block2 in _fn.Blocks)
		{
			foreach (Stmt stmt2 in block2.Stmts)
			{
				if (stmt2 is StoreStmt { Value: VarRef value2 } storeStmt && cands.ContainsKey(value2.Var))
				{
					Check(storeStmt.Address);
					continue;
				}
				foreach (Expr item2 in stmt2.Operands())
				{
					Check(item2);
				}
			}
			foreach (PhiNode phi in block2.Phis)
			{
				foreach (Expr value3 in phi.Inputs.Values)
				{
					Check(value3);
				}
			}
		}
		bool result = false;
		foreach (var (item, assign3) in cands)
		{
			if (laneUsed.Contains(item) && !bad.Contains(item))
			{
				assign3.Value = SplitWide(assign3.Value);
				result = true;
			}
		}
		return result;
		void Check(Expr e)
		{
			if (e is Lane { Vec: VarRef vec } && cands.ContainsKey(vec.Var))
			{
				laneUsed.Add(vec.Var);
				return;
			}
			VarRef varRef = default(VarRef);
			bool flag;
			if (e is Trunc { Width: var width } trunc && (width == 32 || width == 64))
			{
				varRef = trunc.A as VarRef;
				if ((object)varRef != null)
				{
					flag = true;
					goto IL_0078;
				}
			}
			flag = false;
			goto IL_0078;
			IL_0078:
			if (flag && cands.ContainsKey(varRef.Var))
			{
				laneUsed.Add(varRef.Var);
			}
			else
			{
				if (!(e is VarRef varRef2) || !cands.ContainsKey(varRef2.Var))
				{
					foreach (Expr item3 in ExprUtil.Children(e))
					{
						Check(item3);
					}
					return;
				}
				bad.Add(varRef2.Var);
			}
		}
	}

	private static bool IsScalarFloat(Expr e)
	{
		if (e is FConst fConst)
		{
			if (!fConst.IsDouble)
			{
				return true;
			}
		}
		else if (e is StructPart structPart)
		{
			if (!structPart.IsDouble)
			{
				return true;
			}
		}
		else if (e is FBin fBin)
		{
			if (!fBin.IsDouble)
			{
				goto IL_00a5;
			}
		}
		else if (e is FUn fUn)
		{
			if (!fUn.IsDouble)
			{
				goto IL_00a5;
			}
		}
		else
		{
			if (e is VarRef varRef)
			{
				Var var = varRef.Var;
				if (var != null && var.Class == RegClass.Float)
				{
					return varRef.Var.Bits == 32;
				}
				return varRef.Var.Type.Kind == CsKind.Float;
			}
			if (e is Trunc { Width: 32 })
			{
				return true;
			}
		}
		return false;
		IL_00a5:
		return true;
	}

	private bool SplitFlagPhis()
	{
		bool result = false;
		foreach (Block block2 in _fn.Blocks)
		{
			foreach (PhiNode item in block2.Phis.ToList())
			{
				PhiNode phi = item;
				if (phi.Dst.Class != RegClass.Flags)
				{
					continue;
				}
				int mentions = 0;
				int viaCc = 0;
				int num = 0;
				HashSet<Cc> ccs = new HashSet<Cc>();
				foreach (Block block3 in _fn.Blocks)
				{
					foreach (Stmt stmt in block3.Stmts)
					{
						foreach (Expr item2 in stmt.Operands())
						{
							Count(item2);
						}
					}
					foreach (PhiNode phi2 in block3.Phis)
					{
						foreach (Expr value in phi2.Inputs.Values)
						{
							if (phi2.Dst.Class == RegClass.Flags && value is VarRef varRef)
							{
								Var var = varRef.Var;
								if (var == phi.Dst)
								{
									num++;
									mentions++;
									continue;
								}
							}
							Count(value);
						}
					}
				}
				if (ccs.Count == 0 || mentions != viaCc + num)
				{
					continue;
				}
				foreach (Cc item3 in ccs)
				{
					Cc cc = item3;
					Var bv = new Var(RegClass.Int, -8000 - Interlocked.Increment(ref _flagPhiId), 1)
					{
						Bits = 64,
						Type = CsType.Bool
					};
					PhiNode phiNode = new PhiNode(bv, phi.Arch);
					foreach (var (key, expr2) in phi.Inputs)
					{
						phiNode.Inputs[key] = ((expr2 is Undef) ? new Undef() : ((expr2 is VarRef varRef2 && varRef2.Var == phi.Dst) ? new VarRef(bv) : Simplify.Fold(new CcOf(cc, expr2))));
					}
					block2.Phis.Add(phiNode);
					foreach (Block block4 in _fn.Blocks)
					{
						foreach (Stmt stmt2 in block4.Stmts)
						{
							stmt2.MapExprs(Rewrite);
						}
						foreach (PhiNode phi3 in block4.Phis)
						{
							if (phi3 == phiNode)
							{
								continue;
							}
							foreach (Block item4 in phi3.Inputs.Keys.ToList())
							{
								phi3.Inputs[item4] = Rewrite(phi3.Inputs[item4]);
							}
						}
					}
					Expr Rewrite(Expr e)
					{
						return ExprUtil.Map(e, (Expr n) => (!(n is CcOf { Flags: VarRef flags } ccOf) || flags.Var != phi.Dst || ccOf.Cc != cc) ? n : new VarRef(bv));
					}
				}
				result = true;
				void Count(Expr e)
				{
					ExprUtil.Visit(e, delegate(Expr n)
					{
						if (n is VarRef varRef3 && varRef3.Var == phi.Dst)
						{
							mentions++;
						}
						else if (n is CcOf { Flags: VarRef flags } ccOf && flags.Var == phi.Dst)
						{
							viaCc++;
							ccs.Add(ccOf.Cc);
						}
					});
				}
			}
		}
		return result;
	}

	public bool FoldAll()
	{
		UpdateFloatWidths();
		bool changed = SplitVectorLoads();
		changed |= ScalarizePacks();
		changed |= SplitFlagPhis();
		foreach (Block block in _fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				stmt.MapExprs(delegate(Expr e)
				{
					Expr expr = Simplify.Fold(e);
					if ((object)expr != e && !expr.Equals(e))
					{
						changed = true;
					}
					return expr;
				});
			}
		}
		return changed;
	}

	public static bool IsTrivial(Expr e, int depth = 0)
	{
		if (!(e is Const) && !(e is FConst) && !(e is StackAddr) && !(e is StaticBase) && !(e is NullConst) && !(e is StringLit) && !(e is ClassOf) && !(e is MethodInfoOf) && !(e is MethodSpecOf) && !(e is FieldInfoOf) && !(e is TypeObjOf) && !(e is BoolConst))
		{
			if (!(e is VarRef) && !(e is Undef))
			{
				if (!(e is StructPart structPart))
				{
					if (!(e is Pack pack))
					{
						if (!(e is Lane lane))
						{
							if (!(e is Trunc trunc))
							{
								if (!(e is Ext ext))
								{
									if (!(e is FlagsSub flagsSub))
									{
										if (!(e is FlagsAdd flagsAdd))
										{
											if (!(e is FlagsTest flagsTest))
											{
												if (!(e is FlagsFloat flagsFloat))
												{
													if (!(e is FlagsConst))
													{
														if (!(e is FlagsSelect flagsSelect))
														{
															if (!(e is CcOf ccOf))
															{
																if (e is Cmp cmp)
																{
																	return IsTrivial(cmp.A, depth + 1) && IsTrivial(cmp.B, depth + 1);
																}
																return false;
															}
															return IsTrivial(ccOf.Flags, depth + 1);
														}
														return IsTrivial(flagsSelect.Cond, depth + 1) && IsTrivial(flagsSelect.IfTrue, depth + 1) && IsTrivial(flagsSelect.IfFalse, depth + 1);
													}
													return true;
												}
												return IsTrivial(flagsFloat.A, depth + 1) && IsTrivial(flagsFloat.B, depth + 1);
											}
											return IsTrivial(flagsTest.A, depth + 1) && IsTrivial(flagsTest.B, depth + 1);
										}
										return IsTrivial(flagsAdd.A, depth + 1) && IsTrivial(flagsAdd.B, depth + 1);
									}
									return IsTrivial(flagsSub.A, depth + 1) && IsTrivial(flagsSub.B, depth + 1);
								}
								return depth < 2 && IsTrivial(ext.A, depth + 1);
							}
							return depth < 2 && IsTrivial(trunc.A, depth + 1);
						}
						return IsTrivial(lane.Vec, depth + 1);
					}
					return depth < 2 && pack.Lanes.All((Expr l) => IsTrivial(l, depth + 1));
				}
				return IsTrivial(structPart.Struct, depth + 1);
			}
			return true;
		}
		return true;
	}

	private bool Propagate()
	{
		Dictionary<Var, Expr> dictionary = new Dictionary<Var, Expr>();
		Expr value;
		foreach (Block block in _fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				if (stmt is Assign assign && !assign.Dst.IsArch && !assign.Dst.IsMutable && IsTrivial(assign.Value) && (!(assign.Value is VarRef varRef) || varRef.Var != assign.Dst))
				{
					dictionary[assign.Dst] = assign.Value;
				}
			}
			foreach (PhiNode phi in block.Phis)
			{
				Expr expr = null;
				bool flag = true;
				foreach (KeyValuePair<Block, Expr> input in phi.Inputs)
				{
					input.Deconstruct(out var _, out value);
					Expr expr2 = value;
					if (expr2 is VarRef varRef2 && varRef2.Var == phi.Dst)
					{
						continue;
					}
					Expr expr3 = Resolve(expr2, dictionary);
					if (!(expr3 is Undef))
					{
						if ((object)expr == null)
						{
							expr = expr3;
						}
						else if (!expr.Equals(expr3))
						{
							flag = false;
							break;
						}
					}
				}
				if (flag && (object)expr != null && IsTrivial(expr))
				{
					dictionary[phi.Dst] = expr;
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return false;
		}
		Dictionary<Var, Expr> resolvedMap = new Dictionary<Var, Expr>();
		foreach (KeyValuePair<Var, Expr> item in dictionary)
		{
			item.Deconstruct(out var key2, out value);
			Var key3 = key2;
			Expr e = value;
			resolvedMap[key3] = Resolve(e, dictionary);
		}
		foreach (Block block2 in _fn.Blocks)
		{
			foreach (Stmt stmt2 in block2.Stmts)
			{
				stmt2.MapExprs(Apply);
			}
			foreach (PhiNode phi2 in block2.Phis)
			{
				foreach (Block item2 in phi2.Inputs.Keys.ToList())
				{
					phi2.Inputs[item2] = Apply(phi2.Inputs[item2]);
				}
			}
		}
		return true;
		Expr Apply(Expr e2)
		{
			Expr value2;
			return ExprUtil.Map(e2, (Expr n) => (!(n is VarRef varRef3) || !resolvedMap.TryGetValue(varRef3.Var, out value2)) ? n : value2);
		}
	}

	private static Expr Resolve(Expr e, Dictionary<Var, Expr> subst)
	{
		for (int i = 0; i < 64; i++)
		{
			Expr value;
			Expr expr = ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !subst.TryGetValue(varRef.Var, out value)) ? n : value);
			if (expr.Equals(e))
			{
				return expr;
			}
			e = expr;
		}
		return e;
	}

	public Dictionary<Var, int> CountUses()
	{
		Dictionary<Var, int> dictionary = new Dictionary<Var, int>();
		foreach (Block block in _fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				foreach (Expr item in stmt.Operands())
				{
					ExprUtil.CountVars(item, dictionary);
				}
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Expr value in phi.Inputs.Values)
				{
					ExprUtil.CountVars(value, dictionary);
				}
			}
		}
		return dictionary;
	}

	private bool RemoveDead()
	{
		HashSet<Var> live = new HashSet<Var>();
		Stack<Var> work = new Stack<Var>();
		Dictionary<Var, Assign> dictionary = new Dictionary<Var, Assign>();
		Dictionary<Var, List<Assign>> dictionary2 = new Dictionary<Var, List<Assign>>();
		Dictionary<Var, PhiNode> dictionary3 = new Dictionary<Var, PhiNode>();
		foreach (Block block in _fn.Blocks)
		{
			foreach (PhiNode phi in block.Phis)
			{
				dictionary3[phi.Dst] = phi;
			}
			foreach (Stmt stmt2 in block.Stmts)
			{
				if (stmt2 is Assign assign)
				{
					if (assign.Dst.IsMutable)
					{
						if (!dictionary2.TryGetValue(assign.Dst, out var value))
						{
							value = (dictionary2[assign.Dst] = new List<Assign>());
						}
						value.Add(assign);
					}
					else
					{
						dictionary[assign.Dst] = assign;
					}
					if (!HasEffects(assign.Value))
					{
						continue;
					}
					foreach (Expr item in stmt2.Operands())
					{
						MarkExpr(item);
					}
					continue;
				}
				foreach (Expr item2 in stmt2.Operands())
				{
					MarkExpr(item2);
				}
			}
		}
		while (work.Count > 0)
		{
			Var key = work.Pop();
			Assign value3;
			if (dictionary2.TryGetValue(key, out var value2))
			{
				foreach (Assign item3 in value2)
				{
					MarkExpr(item3.Value);
				}
			}
			else if (dictionary.TryGetValue(key, out value3))
			{
				MarkExpr(value3.Value);
			}
			else
			{
				if (!dictionary3.TryGetValue(key, out var value4))
				{
					continue;
				}
				foreach (Expr value5 in value4.Inputs.Values)
				{
					MarkExpr(value5);
				}
			}
		}
		bool flag = false;
		foreach (Block block2 in _fn.Blocks)
		{
			for (int num = block2.Stmts.Count - 1; num >= 0; num--)
			{
				Stmt stmt = block2.Stmts[num];
				if (!(stmt is Assign assign2))
				{
					if (!(stmt is CallStmt callStmt))
					{
						if (stmt is AsmStmt asmStmt)
						{
							flag |= asmStmt.Writes.RemoveAll((Var o) => !live.Contains(o)) > 0;
						}
					}
					else
					{
						flag |= callStmt.Outputs.RemoveAll((Var o) => !live.Contains(o)) > 0;
					}
				}
				else if (!live.Contains(assign2.Dst) && !HasEffects(assign2.Value))
				{
					block2.Stmts.RemoveAt(num);
					flag = true;
				}
			}
			flag |= block2.Phis.RemoveAll((PhiNode p) => !live.Contains(p.Dst)) > 0;
		}
		return flag;
		void MarkExpr(Expr e)
		{
			ExprUtil.Visit(e, delegate(Expr n)
			{
				if (n is VarRef varRef && live.Add(varRef.Var))
				{
					work.Push(varRef.Var);
				}
			});
		}
	}

	private static bool HasEffects(Expr e)
	{
		bool effect = false;
		ExprUtil.Visit(e, delegate(Expr n)
		{
			if ((n is CallExpr || n is NewObject || n is NewArray || n is BoxOf) ? true : false)
			{
				effect = true;
			}
		});
		return effect;
	}
}
