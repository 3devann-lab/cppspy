using System;
using System.Linq;
using System.Numerics;

namespace CppSpy.Core.Decompiler;

public static class Simplify
{
	public static ulong MaskOf(int bits)
	{
		if (bits < 64)
		{
			return (ulong)((1L << bits) - 1);
		}
		return ulong.MaxValue;
	}

	public static Const MakeConst(long value, int bits)
	{
		return new Const((bits >= 64) ? value : (value & (long)MaskOf(bits)), bits);
	}

	public static long SignExtend(long value, int fromBits)
	{
		if (fromBits < 64)
		{
			return value << 64 - fromBits >> 64 - fromBits;
		}
		return value;
	}

	public static Expr Fold(Expr e)
	{
		for (int i = 0; i < 8; i++)
		{
			Expr expr = ExprUtil.Map(e, Step);
			if (expr.Equals(e))
			{
				return expr;
			}
			e = expr;
		}
		return e;
	}

	public static Expr Step(Expr e)
	{
		if (!(e is Trunc t))
		{
			if (!(e is Ext x))
			{
				if (!(e is Bin b))
				{
					if (!(e is Un u))
					{
						if (!(e is Cmp c))
						{
							if (!(e is CcOf c2))
							{
								if (!(e is BoolNot n))
								{
									if (!(e is BoolAnd a))
									{
										if (!(e is BoolOr o))
										{
											if (!(e is Select s))
											{
												if (!(e is FBin f))
												{
													if (!(e is FUn f2))
													{
														if (!(e is Cvt c3))
														{
															if (!(e is Lane l))
															{
																if (!(e is Pack p))
																{
																	if (e is Load load)
																	{
																		Expr addr = load.Addr;
																		if (!(addr is Select obj))
																		{
																			if (addr is VarRef varRef)
																			{
																				Var var = varRef.Var;
																				if (var != null && !var.IsMutable && var.Def is Assign { Value: Select value })
																				{
																					Load load2 = load;
																					Expr ifTrue = value.IfTrue;
																					bool flag = ((ifTrue is Const || ifTrue is Undef) ? true : false);
																					bool flag2 = !flag;
																					if (flag2)
																					{
																						Expr ifFalse = value.IfFalse;
																						bool flag3 = ((ifFalse is Const || ifFalse is Undef) ? true : false);
																						flag2 = !flag3;
																					}
																					if (flag2)
																					{
																						return new Select(value.Cond, load2 with
																						{
																							Addr = value.IfTrue
																						}, load2 with
																						{
																							Addr = value.IfFalse
																						});
																					}
																				}
																			}
																			else if (addr is Bin { Op: BinOp.Add, A: VarRef a2 } bin)
																			{
																				Var var2 = a2.Var;
																				if (var2 != null && !var2.IsMutable && var2.Def is Assign { Value: Select value2 } && bin.B is Const b2)
																				{
																					Load load3 = load;
																					Expr ifTrue = value2.IfTrue;
																					bool flag2 = ((ifTrue is Const || ifTrue is Undef) ? true : false);
																					bool flag = !flag2;
																					if (flag)
																					{
																						Expr ifFalse = value2.IfFalse;
																						bool flag3 = ((ifFalse is Const || ifFalse is Undef) ? true : false);
																						flag = !flag3;
																					}
																					if (flag)
																					{
																						return new Select(value2.Cond, load3 with
																						{
																							Addr = new Bin(BinOp.Add, value2.IfTrue, b2, bin.Width)
																						}, load3 with
																						{
																							Addr = new Bin(BinOp.Add, value2.IfFalse, b2, bin.Width)
																						});
																					}
																				}
																			}
																		}
																		else
																		{
																			Expr ifTrue = obj.IfTrue;
																			bool flag2 = ((ifTrue is Const || ifTrue is Undef) ? true : false);
																			bool flag = !flag2;
																			if (flag)
																			{
																				Expr ifFalse = obj.IfFalse;
																				bool flag3 = ((ifFalse is Const || ifFalse is Undef) ? true : false);
																				flag = !flag3;
																			}
																			if (flag)
																			{
																				return new Select(obj.Cond, load with
																				{
																					Addr = obj.IfTrue
																				}, load with
																				{
																					Addr = obj.IfFalse
																				});
																			}
																		}
																	}
																	return e;
																}
																return FoldPack(p);
															}
															return FoldLane(l);
														}
														return FoldCvt(c3);
													}
													return FoldFUn(f2);
												}
												return FoldFBin(f);
											}
											return FoldSelect(s);
										}
										return FoldOr(o);
									}
									return FoldAnd(a);
								}
								return FoldNot(n);
							}
							return ResolveCc(c2);
						}
						return FoldCmp(c);
					}
					return FoldUn(u);
				}
				return FoldBin(b);
			}
			return FoldExt(x);
		}
		return FoldTrunc(t);
	}

	private static Expr FoldTrunc(Trunc t)
	{
		Expr a = t.A;
		if (!(a is Const obj))
		{
			if (!(a is FConst))
			{
				if (!(a is Trunc trunc))
				{
					if (!(a is Pack pack))
					{
						if (a is Load load)
						{
							if (load.IsFloat && load.Bytes * 8 > t.Width)
							{
								return new Load(load.Addr, t.Width / 8, Signed: false, IsFloat: true);
							}
							Load load2 = load;
							if (load2.Bytes * 8 == t.Width && !load2.IsFloat)
							{
								return load2;
							}
							Load load3 = load;
							if (load3.Bytes * 8 >= t.Width && !load3.IsFloat)
							{
								return new Load(load3.Addr, t.Width / 8, load3.Signed);
							}
						}
						else if (a is VarRef varRef)
						{
							Var var = varRef.Var;
							if (var != null && var.Class == RegClass.Float)
							{
								if (varRef.Var.Bits == t.Width)
								{
									return varRef;
								}
								VarRef varRef2 = varRef;
								if (varRef2.Var.Bits < t.Width)
								{
									return varRef2;
								}
							}
						}
						else if (!(a is Ext ext))
						{
							if (a is Bin { Op: var op } bin)
							{
								if ((op <= BinOp.Mul || op - 5 <= BinOp.SDiv) && bin.Width > t.Width)
								{
									return new Bin(bin.Op, bin.A, bin.B, t.Width);
								}
								Bin bin2 = bin;
								if (bin2.Width == t.Width)
								{
									return bin2;
								}
							}
							else if (a is Un { Op: var op2 } un)
							{
								if (op2 <= UnOp.Not && un.Width > t.Width)
								{
									return new Un(un.Op, un.A, t.Width);
								}
							}
							else if (a is Select obj2)
							{
								return new Select(obj2.Cond, FoldTrunc(new Trunc(obj2.IfTrue, t.Width)), FoldTrunc(new Trunc(obj2.IfFalse, t.Width)));
							}
						}
						else
						{
							if (t.Width <= ext.FromBits)
							{
								if (t.Width != ext.A.Bits)
								{
									return new Trunc(ext.A, t.Width);
								}
								return ext.A;
							}
							Ext ext2 = ext;
							if (t.Width == 32 && ext2.FromBits == 32 && ext2.A.Bits == 32)
							{
								return ext2.A;
							}
						}
					}
					else
					{
						if (t.Width == 32)
						{
							return pack.Lanes[0];
						}
						Pack pack2 = pack;
						if (t.Width == 64 && pack2.Lanes.Count == 2)
						{
							return pack2;
						}
						Pack pack3 = pack;
						if (t.Width == 64 && pack3.Lanes.Count > 2)
						{
							return new Pack(pack3.Lanes.Take(2).ToList());
						}
					}
					if (t.Width >= 64 && t.A.Bits >= 64)
					{
						return t.A;
					}
					if (t.A.Bits != 0 && t.A.Bits <= t.Width && !(t.A is VarRef) && !(t.A is Load))
					{
						return t.A;
					}
					return t;
				}
				return new Trunc(trunc.A, Math.Min(trunc.Width, t.Width));
			}
			return t.A;
		}
		return MakeConst(obj.Value, t.Width);
	}

	private static Expr FoldExt(Ext x)
	{
		Expr a = x.A;
		if (!(a is Const obj))
		{
			if (!(a is Ext ext))
			{
				if (!(a is Trunc trunc))
				{
					if (a is Load load)
					{
						if (!x.Signed && !load.Signed && !load.IsFloat && load.Bytes * 8 <= x.FromBits)
						{
							return load;
						}
						Load load2 = load;
						if (x.Signed && load2.Signed && !load2.IsFloat && load2.Bytes * 8 <= x.FromBits)
						{
							return load2;
						}
					}
				}
				else if (trunc.Width == x.FromBits && trunc.A.Bits == x.FromBits)
				{
					if (!x.Signed)
					{
						return new Ext(Signed: false, x.FromBits, trunc.A);
					}
					return x;
				}
			}
			else
			{
				if (ext.Signed == x.Signed && ext.FromBits <= x.FromBits)
				{
					return ext;
				}
				Ext ext2 = ext;
				if (!ext2.Signed && x.Signed && ext2.FromBits < x.FromBits)
				{
					return ext2;
				}
			}
			return x;
		}
		if (!x.Signed)
		{
			return new Const(obj.Value & (long)MaskOf(x.FromBits));
		}
		return new Const(SignExtend(obj.Value, x.FromBits));
	}

	private static Expr FoldBin(Bin b)
	{
		int width = b.Width;
		Expr a = b.A;
		Expr b2 = b.B;
		Expr expr = a;
		if (expr is Const a2 && b2 is Const b3)
		{
			return EvalBin(b.Op, a2, b3, width);
		}
		if (b.Op == BinOp.Add && width == 64)
		{
			if (expr is StackAddr stackAddr && b2 is Const obj)
			{
				return new StackAddr(stackAddr.Offset + obj.Value);
			}
			if (b2 is StackAddr stackAddr2 && expr is Const obj2)
			{
				return new StackAddr(stackAddr2.Offset + obj2.Value);
			}
		}
		if (b.Op == BinOp.Sub && width == 64 && expr is StackAddr stackAddr3 && b2 is Const obj3)
		{
			return new StackAddr(stackAddr3.Offset - obj3.Value);
		}
		bool flag;
		switch (b.Op)
		{
		case BinOp.Add:
		case BinOp.Mul:
		case BinOp.And:
		case BinOp.Or:
		case BinOp.Xor:
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag && expr is Const && !(b2 is Const))
		{
			return new Bin(b.Op, b2, expr, width);
		}
		Bin bin = default(Bin);
		Const obj5 = default(Const);
		bool flag3;
		BinOp op;
		bool flag2;
		if (b2 is Const { Value: var value })
		{
			int num;
			switch (b.Op)
			{
			case BinOp.Add:
			case BinOp.Sub:
			case BinOp.Or:
			case BinOp.Xor:
			case BinOp.Shl:
			case BinOp.LShr:
			case BinOp.AShr:
			case BinOp.Ror:
				if (value == 0L)
				{
					return expr;
				}
				break;
			case BinOp.Mul:
				num = 1;
				goto IL_01a0;
			case BinOp.SDiv:
			case BinOp.UDiv:
				num = 3;
				goto IL_01a0;
			case BinOp.And:
				{
					num = 4;
					goto IL_01ba;
				}
				IL_01a0:
				if (value != 1)
				{
					if (num == 1)
					{
						num = 2;
						goto IL_01ba;
					}
					if (num == 3)
					{
						break;
					}
				}
				return expr;
				IL_01ba:
				if (value != 0L)
				{
					if (num == 2)
					{
						break;
					}
					if (num == 4)
					{
						if (value == (long)MaskOf(width) || value == -1)
						{
							return expr;
						}
						break;
					}
				}
				return new Const(0L, width);
			}
			op = b.Op;
			flag = op <= BinOp.Sub;
			flag2 = flag;
			if (flag2)
			{
				bin = expr as Bin;
				if ((object)bin != null)
				{
					BinOp op2 = bin.Op;
					if (op2 <= BinOp.Sub)
					{
						obj5 = bin.B as Const;
						if ((object)obj5 != null)
						{
							flag3 = true;
							goto IL_0234;
						}
					}
				}
				flag3 = false;
				goto IL_0234;
			}
			goto IL_0238;
		}
		goto IL_0453;
		IL_0238:
		if (flag2 && bin.Width == width)
		{
			long num2 = ((bin.Op == BinOp.Add) ? obj5.Value : (-obj5.Value));
			long num3 = ((b.Op == BinOp.Add) ? value : (-value));
			long num4 = num2 + num3;
			if (num4 != 0L)
			{
				if (num4 <= 0)
				{
					return new Bin(BinOp.Sub, bin.A, MakeConst(-num4, width), width);
				}
				return new Bin(BinOp.Add, bin.A, MakeConst(num4, width), width);
			}
			return bin.A;
		}
		if (b.Op == BinOp.Sub && width == 64 && value < 0 && value > -65536)
		{
			return new Bin(BinOp.Add, expr, new Const(-value, width), width);
		}
		if (b.Op == BinOp.Add && width == 64 && value < 0 && value > -65536)
		{
			return new Bin(BinOp.Sub, expr, new Const(-value, width), width);
		}
		op = b.Op;
		flag2 = op - 8 <= BinOp.Sub;
		if (flag2 && expr is Bin { Op: var op3, B: Const b4 } bin2 && op3 == b.Op && bin2.Width == width && value + b4.Value < width)
		{
			return new Bin(b.Op, bin2.A, new Const(value + b4.Value, 32), width);
		}
		if (b.Op == BinOp.And && expr is Bin { Op: BinOp.And, B: Const b5 } bin3 && bin3.Width == width)
		{
			return new Bin(BinOp.And, bin3.A, MakeConst(b5.Value & value, width), width);
		}
		if (b.Op == BinOp.Mul && expr is Bin { Op: BinOp.Mul, B: Const b6 } bin4 && bin4.Width == width)
		{
			return new Bin(BinOp.Mul, bin4.A, MakeConst(b6.Value * value, width), width);
		}
		goto IL_0453;
		IL_0234:
		flag2 = flag3;
		goto IL_0238;
		IL_0453:
		if (expr.Equals(b2))
		{
			op = b.Op;
			if ((op == BinOp.Sub || op == BinOp.Xor) ? true : false)
			{
				return new Const(0L, width);
			}
			op = b.Op;
			if (op - 5 <= BinOp.Sub)
			{
				return expr;
			}
		}
		if (expr is Const { Value: 0L })
		{
			if (b.Op == BinOp.Sub)
			{
				return new Un(UnOp.Neg, b2, width);
			}
			op = b.Op;
			if ((op == BinOp.Add || op - 6 <= BinOp.Sub) ? true : false)
			{
				return b2;
			}
			switch (b.Op)
			{
			case BinOp.Mul:
			case BinOp.And:
			case BinOp.Shl:
			case BinOp.LShr:
			case BinOp.AShr:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			if (flag2)
			{
				return new Const(0L, width);
			}
		}
		if (b.Op == BinOp.Sub && b2 is Un { Op: UnOp.Neg } un)
		{
			return new Bin(BinOp.Add, expr, un.A, width);
		}
		if (b.Op == BinOp.Sub && expr is Bin { Op: BinOp.Add } bin5 && bin5.Width == width)
		{
			if (bin5.B.Equals(b2))
			{
				return bin5.A;
			}
			if (bin5.A.Equals(b2))
			{
				return bin5.B;
			}
		}
		if (b.Op == BinOp.Add && b2 is Un { Op: UnOp.Neg } un2)
		{
			return new Bin(BinOp.Sub, expr, un2.A, width);
		}
		return b;
	}

	private static Expr EvalBin(BinOp op, Const a, Const b, int w)
	{
		ulong num = MaskOf(w);
		ulong num2 = (ulong)a.Value & num;
		ulong num3 = (ulong)b.Value & num;
		long num4 = SignExtend((long)num2, w);
		long num5 = SignExtend((long)num3, w);
		ulong value;
		switch (op)
		{
		case BinOp.Add:
			value = num2 + num3;
			break;
		case BinOp.Sub:
			value = num2 - num3;
			break;
		case BinOp.Mul:
			value = num2 * num3;
			break;
		case BinOp.And:
			value = num2 & num3;
			break;
		case BinOp.Or:
			value = num2 | num3;
			break;
		case BinOp.Xor:
			value = num2 ^ num3;
			break;
		case BinOp.Shl:
		{
			int num6 = (int)(num3 % (ulong)w);
			value = num2 << num6;
			break;
		}
		case BinOp.LShr:
		{
			int num8 = (int)(num3 % (ulong)w);
			value = num2 >> num8;
			break;
		}
		case BinOp.AShr:
			value = (ulong)(num4 >> (int)(num3 % (ulong)w));
			break;
		case BinOp.Ror:
		{
			int num7 = (int)(num3 % (ulong)w);
			value = ((num7 == 0) ? num2 : (((num2 >> num7) | (num2 << w - num7)) & num));
			break;
		}
		case BinOp.UDiv:
			if (num3 == 0L)
			{
				return new Bin(op, a, b, w);
			}
			value = num2 / num3;
			break;
		case BinOp.SDiv:
			if (num5 == 0L)
			{
				return new Bin(op, a, b, w);
			}
			value = (ulong)(num4 / num5);
			break;
		default:
			return new Bin(op, a, b, w);
		}
		return MakeConst((long)value, w);
	}

	private static Expr FoldUn(Un u)
	{
		if (u.A is Const obj)
		{
			ulong num = MaskOf(u.Width);
			ulong num2 = (ulong)obj.Value & num;
			switch (u.Op)
			{
			case UnOp.Neg:
				return MakeConst((long)(0 - num2), u.Width);
			case UnOp.Not:
				return MakeConst((long)(~num2), u.Width);
			case UnOp.Clz:
			{
				int num3 = BitOperations.LeadingZeroCount(num2 << 64 - u.Width);
				return MakeConst((num2 == 0L) ? u.Width : num3, u.Width);
			}
			}
		}
		if (u.Op == UnOp.Not && u.A is Un { Op: UnOp.Not } un && un.Width == u.Width)
		{
			return un.A;
		}
		if (u.Op == UnOp.Neg && u.A is Un { Op: UnOp.Neg } un2 && un2.Width == u.Width)
		{
			return un2.A;
		}
		return u;
	}

	private static Expr FoldNot(BoolNot n)
	{
		Expr a = n.A;
		if (!(a is BoolConst boolConst))
		{
			if (!(a is BoolNot boolNot))
			{
				if (a is Cmp cmp)
				{
					if (!cmp.IsFloat)
					{
						return cmp with
						{
							Cc = InvertCc(cmp.Cc)
						};
					}
				}
				else
				{
					if (a is BoolAnd boolAnd)
					{
						return new BoolOr(FoldNot(new BoolNot(boolAnd.A)), FoldNot(new BoolNot(boolAnd.B)));
					}
					if (a is BoolOr boolOr)
					{
						return new BoolAnd(FoldNot(new BoolNot(boolOr.A)), FoldNot(new BoolNot(boolOr.B)));
					}
				}
				return n;
			}
			return boolNot.A;
		}
		return new BoolConst(!boolConst.Value);
	}

	private static Expr FoldAnd(BoolAnd a)
	{
		if (a.A is BoolConst { Value: false } || a.B is BoolConst { Value: false })
		{
			return new BoolConst(Value: false);
		}
		if (a.A is BoolConst { Value: not false })
		{
			return a.B;
		}
		if (a.B is BoolConst { Value: not false })
		{
			return a.A;
		}
		if (a.A.Equals(a.B))
		{
			return a.A;
		}
		return a;
	}

	private static Expr FoldOr(BoolOr o)
	{
		if (o.A is BoolConst { Value: not false } || o.B is BoolConst { Value: not false })
		{
			return new BoolConst(Value: true);
		}
		if (o.A is BoolConst { Value: false })
		{
			return o.B;
		}
		if (o.B is BoolConst { Value: false })
		{
			return o.A;
		}
		if (o.A.Equals(o.B))
		{
			return o.A;
		}
		return o;
	}

	private static Expr FoldSelect(Select s)
	{
		if (s.Cond is BoolConst boolConst)
		{
			if (!boolConst.Value)
			{
				return s.IfFalse;
			}
			return s.IfTrue;
		}
		if (s.IfTrue.Equals(s.IfFalse))
		{
			return s.IfTrue;
		}
		if (s.IfTrue is BoolConst boolConst2 && s.IfFalse is BoolConst boolConst3)
		{
			if (boolConst2.Value != boolConst3.Value)
			{
				if (!boolConst2.Value)
				{
					return new BoolNot(s.Cond);
				}
				return s.Cond;
			}
			return boolConst2;
		}
		if (IsBoolish(s.IfTrue) && s.IfFalse is BoolConst { Value: false })
		{
			return new BoolAnd(s.Cond, s.IfTrue);
		}
		if (IsBoolish(s.IfTrue) && s.IfFalse is BoolConst { Value: not false })
		{
			return new BoolOr(new BoolNot(s.Cond), s.IfTrue);
		}
		if (IsBoolish(s.IfFalse) && s.IfTrue is BoolConst { Value: not false })
		{
			return new BoolOr(s.Cond, s.IfFalse);
		}
		if (IsBoolish(s.IfFalse) && s.IfTrue is BoolConst { Value: false })
		{
			return new BoolAnd(new BoolNot(s.Cond), s.IfFalse);
		}
		if (s.Cond is BoolNot boolNot)
		{
			return new Select(boolNot.A, s.IfFalse, s.IfTrue);
		}
		return s;
	}

	private static bool IsBoolish(Expr e)
	{
		if (e is Cmp || e is BoolAnd || e is BoolOr || e is BoolNot || e is BoolConst)
		{
			return true;
		}
		return false;
	}

	public static Cc InvertCc(Cc cc)
	{
		return cc switch
		{
			Cc.Al => Cc.Nv, 
			Cc.Nv => Cc.Al, 
			_ => cc ^ Cc.Ne, 
		};
	}

	private static Cc SwapCc(Cc cc)
	{
		return cc switch
		{
			Cc.Hs => Cc.Ls, 
			Cc.Ls => Cc.Hs, 
			Cc.Lo => Cc.Hi, 
			Cc.Hi => Cc.Lo, 
			Cc.Ge => Cc.Le, 
			Cc.Le => Cc.Ge, 
			Cc.Lt => Cc.Gt, 
			Cc.Gt => Cc.Lt, 
			_ => cc, 
		};
	}

	private static Expr FoldCmp(Cmp c)
	{
		int width = c.Width;
		if (c.A is Const obj && c.B is Const obj2 && !c.IsFloat)
		{
			ulong num = MaskOf(width);
			ulong num2 = (ulong)obj.Value & num;
			ulong num3 = (ulong)obj2.Value & num;
			long num4 = SignExtend((long)num2, width);
			long num5 = SignExtend((long)num3, width);
			return new BoolConst(c.Cc switch
			{
				Cc.Eq => num2 == num3, 
				Cc.Ne => num2 != num3, 
				Cc.Hs => num2 >= num3, 
				Cc.Lo => num2 < num3, 
				Cc.Hi => num2 > num3, 
				Cc.Ls => num2 <= num3, 
				Cc.Ge => num4 >= num5, 
				Cc.Lt => num4 < num5, 
				Cc.Gt => num4 > num5, 
				Cc.Le => num4 <= num5, 
				_ => false, 
			});
		}
		if (c.A is Const && !(c.B is Const))
		{
			return new Cmp(SwapCc(c.Cc), c.B, c.A, width, c.IsFloat);
		}
		if (c.IsFloat)
		{
			return c;
		}
		bool flag = c.B is Const obj3 && obj3.Value == 0;
		if (flag)
		{
			Cc cc = c.Cc;
			bool flag2 = cc <= Cc.Ne;
			flag = flag2;
		}
		if (flag)
		{
			Expr expr = c.A;
			if ((expr is Trunc || expr is Ext) ? true : false)
			{
				Expr expr2 = expr;
				while ((expr2 is Trunc || expr2 is Ext) ? true : false)
				{
					expr2 = ((expr2 is Trunc trunc) ? trunc.A : ((Ext)expr2).A);
				}
				if (IsBoolish(expr2) || expr2 is Select)
				{
					expr = expr2;
				}
			}
			if (expr is Select { IfTrue: Const ifTrue } obj4 && ifTrue.Value == 1 && obj4.IfFalse is Const { Value: 0L })
			{
				if (c.Cc != Cc.Ne)
				{
					return new BoolNot(obj4.Cond);
				}
				return obj4.Cond;
			}
			if (expr is Select { IfTrue: Const { Value: 0L } } obj6 && obj6.IfFalse is Const obj7 && obj7.Value == 1)
			{
				if (c.Cc != Cc.Ne)
				{
					return obj6.Cond;
				}
				return new BoolNot(obj6.Cond);
			}
			if (IsBoolish(expr))
			{
				if (c.Cc != Cc.Ne)
				{
					return new BoolNot(expr);
				}
				return expr;
			}
			if (expr is Bin { Op: BinOp.Sub } bin && bin.Width == width)
			{
				return new Cmp(c.Cc, bin.A, bin.B, width);
			}
			if (expr is Bin { Op: BinOp.Xor } bin2 && bin2.Width == width)
			{
				return new Cmp(c.Cc, bin2.A, bin2.B, width);
			}
		}
		flag = c.B is Const obj8 && obj8.Value == 1;
		if (flag)
		{
			Cc cc = c.Cc;
			bool flag2 = cc <= Cc.Ne;
			flag = flag2;
		}
		if (flag && (IsBoolish(c.A) || (c.A is Select { IfTrue: Const ifTrue3 } obj9 && ifTrue3.Value == 1 && obj9.IfFalse is Const { Value: 0L })))
		{
			Expr expr3 = ((c.A is Select obj11) ? obj11.Cond : c.A);
			if (c.Cc != Cc.Eq)
			{
				return new BoolNot(expr3);
			}
			return expr3;
		}
		return c;
	}

	private static Expr ResolveCc(CcOf c)
	{
		Cc cc = c.Cc;
		switch (cc)
		{
		case Cc.Al:
			return new BoolConst(Value: true);
		case Cc.Nv:
			return new BoolConst(Value: false);
		default:
		{
			Expr flags = c.Flags;
			if (!(flags is FlagsSub flagsSub))
			{
				if (!(flags is FlagsAdd flagsAdd))
				{
					if (!(flags is FlagsTest flagsTest))
					{
						if (!(flags is FlagsFloat s))
						{
							if (!(flags is FlagsConst flagsConst))
							{
								if (flags is FlagsSelect flagsSelect)
								{
									return FoldSelect(new Select(flagsSelect.Cond, ResolveCc(new CcOf(cc, flagsSelect.IfTrue)), ResolveCc(new CcOf(cc, flagsSelect.IfFalse))));
								}
								return c;
							}
							return new BoolConst(EvalNzcv(cc, flagsConst.Nzcv));
						}
						return CcFloat(cc, s) ?? c;
					}
					Expr a = new Bin(BinOp.And, flagsTest.A, flagsTest.B, flagsTest.Width);
					Const b = new Const(0L, flagsTest.Width);
					switch (cc)
					{
					case Cc.Eq:
						return new Cmp(Cc.Eq, a, b, flagsTest.Width);
					case Cc.Ne:
						return new Cmp(Cc.Ne, a, b, flagsTest.Width);
					case Cc.Mi:
					case Cc.Lt:
						return new Cmp(Cc.Lt, a, b, flagsTest.Width);
					case Cc.Pl:
					case Cc.Ge:
						return new Cmp(Cc.Ge, a, b, flagsTest.Width);
					case Cc.Gt:
						return new Cmp(Cc.Gt, a, b, flagsTest.Width);
					case Cc.Le:
						return new Cmp(Cc.Le, a, b, flagsTest.Width);
					case Cc.Lo:
					case Cc.Ls:
						return new BoolConst(Value: true);
					case Cc.Hs:
					case Cc.Hi:
						return new BoolConst(Value: false);
					case Cc.Vc:
						return new BoolConst(Value: true);
					case Cc.Vs:
						return new BoolConst(Value: false);
					default:
						return c;
					}
				}
				Expr b2 = ((flagsAdd.B is Const obj) ? ((Expr)MakeConst(-obj.Value, flagsAdd.Width)) : ((Expr)new Un(UnOp.Neg, flagsAdd.B, flagsAdd.Width)));
				if (cc <= Cc.Ne)
				{
					return new Cmp(cc, flagsAdd.A, b2, flagsAdd.Width);
				}
				return CcSub(cc, flagsAdd.A, b2, flagsAdd.Width) ?? c;
			}
			return CcSub(cc, flagsSub.A, flagsSub.B, flagsSub.Width) ?? c;
		}
		}
	}

	private static Expr? CcSub(Cc cc, Expr a, Expr b, int w)
	{
		switch (cc)
		{
		case Cc.Eq:
		case Cc.Ne:
		case Cc.Hs:
		case Cc.Lo:
		case Cc.Hi:
		case Cc.Ls:
		case Cc.Ge:
		case Cc.Lt:
		case Cc.Gt:
		case Cc.Le:
			return new Cmp(cc, a, b, w);
		case Cc.Mi:
			return new Cmp(Cc.Lt, new Bin(BinOp.Sub, a, b, w), new Const(0L, w), w);
		case Cc.Pl:
			return new Cmp(Cc.Ge, new Bin(BinOp.Sub, a, b, w), new Const(0L, w), w);
		default:
			return null;
		}
	}

	private static Expr? CcFloat(Cc cc, FlagsFloat s)
	{
		switch (cc)
		{
		case Cc.Eq:
			return new Cmp(Cc.Eq, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		case Cc.Ne:
			return new Cmp(Cc.Ne, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		case Cc.Lo:
		case Cc.Mi:
			return Lt();
		case Cc.Ls:
			return Le();
		case Cc.Ge:
			return Ge();
		case Cc.Gt:
			return Gt();
		case Cc.Hs:
		case Cc.Pl:
			return new BoolNot(Lt());
		case Cc.Hi:
			return new BoolNot(Le());
		case Cc.Lt:
			return new BoolNot(Ge());
		case Cc.Le:
			return new BoolNot(Gt());
		case Cc.Vs:
			return new Cmp(Cc.Vs, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		case Cc.Vc:
			return new BoolNot(new Cmp(Cc.Vs, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true));
		default:
			return null;
		}
		Expr Ge()
		{
			return new Cmp(Cc.Ge, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		}
		Expr Gt()
		{
			return new Cmp(Cc.Gt, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		}
		Expr Le()
		{
			return new Cmp(Cc.Le, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		}
		Expr Lt()
		{
			return new Cmp(Cc.Lt, s.A, s.B, s.IsDouble ? 64 : 32, IsFloat: true);
		}
	}

	private static bool EvalNzcv(Cc cc, int nzcv)
	{
		bool flag = (nzcv & 8) != 0;
		bool flag2 = (nzcv & 4) != 0;
		bool flag3 = (nzcv & 2) != 0;
		bool flag4 = (nzcv & 1) != 0;
		return cc switch
		{
			Cc.Eq => flag2, 
			Cc.Ne => !flag2, 
			Cc.Hs => flag3, 
			Cc.Lo => !flag3, 
			Cc.Mi => flag, 
			Cc.Pl => !flag, 
			Cc.Vs => flag4, 
			Cc.Vc => !flag4, 
			Cc.Hi => flag3 && !flag2, 
			Cc.Ls => !flag3 || flag2, 
			Cc.Ge => flag == flag4, 
			Cc.Lt => flag != flag4, 
			Cc.Gt => !flag2 && flag == flag4, 
			Cc.Le => flag2 || flag != flag4, 
			Cc.Al => true, 
			_ => false, 
		};
	}

	private static Expr FoldLane(Lane l)
	{
		Expr vec = l.Vec;
		if (!(vec is Pack pack))
		{
			if (vec is Load load)
			{
				if (load.IsFloat)
				{
					int bytes = load.Bytes;
					if (bytes < 8)
					{
						if (bytes == 4)
						{
							goto IL_01cb;
						}
					}
					else if (l.Index * 4 < load.Bytes)
					{
						return new Load((l.Index == 0) ? load.Addr : new Bin(BinOp.Add, load.Addr, new Const(l.Index * 4)), 4, Signed: false, IsFloat: true);
					}
				}
			}
			else
			{
				if (vec is Select obj)
				{
					return new Select(obj.Cond, new Lane(obj.IfTrue, l.Index), new Lane(obj.IfFalse, l.Index));
				}
				if (!(vec is FConst fConst))
				{
					if (vec is FBin || vec is FUn || vec is Cvt)
					{
						goto IL_01cb;
					}
					if (vec is Trunc trunc)
					{
						if (trunc.Width == 32)
						{
							goto IL_01cb;
						}
					}
					else if (vec is StructPart structPart)
					{
						if (!structPart.IsDouble)
						{
							goto IL_01cb;
						}
					}
					else if (vec is VarRef varRef)
					{
						Var var = varRef.Var;
						if (var != null && var.Class == RegClass.Float && varRef.Var.Bits == 32)
						{
							if (l.Index != 0)
							{
								return new FConst(0.0, IsDouble: false);
							}
							return varRef;
						}
						VarRef varRef2 = varRef;
						if (varRef2.Var.Type.Kind == CsKind.Float)
						{
							if (l.Index != 0)
							{
								return new FConst(0.0, IsDouble: false);
							}
							return varRef2;
						}
					}
				}
				else if (!fConst.IsDouble)
				{
					if (l.Index != 0)
					{
						return new FConst(0.0, IsDouble: false);
					}
					return fConst;
				}
			}
			return l;
		}
		if (l.Index >= pack.Lanes.Count)
		{
			return new FConst(0.0, IsDouble: false);
		}
		return pack.Lanes[l.Index];
		IL_01cb:
		if (l.Index != 0)
		{
			return new FConst(0.0, IsDouble: false);
		}
		return l.Vec;
	}

	private static Expr FoldPack(Pack p)
	{
		if (p.Lanes.Count >= 2 && p.Lanes[0] is Lane { Index: 0 } lane)
		{
			bool flag = true;
			for (int i = 0; i < p.Lanes.Count && flag; i++)
			{
				flag = p.Lanes[i] is Lane lane2 && lane2.Index == i && lane2.Vec.Equals(lane.Vec);
			}
			if (flag && lane.Vec.Bits == p.Bits)
			{
				return lane.Vec;
			}
		}
		return p;
	}

	private static Expr FoldFBin(FBin f)
	{
		if (f.A is FConst fConst && f.B is FConst fConst2)
		{
			double num = f.Op switch
			{
				FOp.Add => fConst.Value + fConst2.Value, 
				FOp.Sub => fConst.Value - fConst2.Value, 
				FOp.Mul => fConst.Value * fConst2.Value, 
				FOp.Div => fConst.Value / fConst2.Value, 
				FOp.Max => Math.Max(fConst.Value, fConst2.Value), 
				FOp.Min => Math.Min(fConst.Value, fConst2.Value), 
				_ => double.NaN, 
			};
			if (!double.IsNaN(num))
			{
				return new FConst(f.IsDouble ? num : ((double)(float)num), f.IsDouble);
			}
		}
		return f;
	}

	private static Expr FoldFUn(FUn f)
	{
		if (f.A is FConst fConst)
		{
			double? num = f.Op switch
			{
				FOp.Neg => 0.0 - fConst.Value, 
				FOp.Abs => Math.Abs(fConst.Value), 
				FOp.Sqrt => Math.Sqrt(fConst.Value), 
				FOp.Floor => Math.Floor(fConst.Value), 
				FOp.Ceil => Math.Ceiling(fConst.Value), 
				FOp.Trunc => Math.Truncate(fConst.Value), 
				_ => null, 
			};
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				return new FConst(f.IsDouble ? valueOrDefault : ((double)(float)valueOrDefault), f.IsDouble);
			}
		}
		if (f.Op == FOp.Neg && f.A is FUn { Op: FOp.Neg } fUn)
		{
			return fUn.A;
		}
		return f;
	}

	private static Expr FoldCvt(Cvt c)
	{
		if (c.Kind == CvtKind.BitsToFloat && c.A is Const obj)
		{
			if (c.ToBits != 64)
			{
				return new FConst(BitConverter.Int32BitsToSingle((int)obj.Value), IsDouble: false);
			}
			return new FConst(BitConverter.Int64BitsToDouble(obj.Value), IsDouble: true);
		}
		if (c.Kind == CvtKind.FloatToFloat && c.A is FConst fConst)
		{
			return new FConst(fConst.Value, c.ToBits == 64);
		}
		if (c.Kind == CvtKind.SIntToFloat && c.A is Const obj2)
		{
			long num = SignExtend(obj2.Value, c.FromBits);
			return new FConst((c.ToBits == 64) ? ((float)num) : ((float)num), c.ToBits == 64);
		}
		if (c.Kind == CvtKind.UIntToFloat && c.A is Const obj3)
		{
			ulong num2 = (ulong)obj3.Value & MaskOf(c.FromBits);
			return new FConst((c.ToBits == 64) ? ((float)num2) : ((float)num2), c.ToBits == 64);
		}
		return c;
	}
}
