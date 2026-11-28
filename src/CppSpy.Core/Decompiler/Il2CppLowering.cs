using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public static class Il2CppLowering
{
	private sealed record CastMatch(Block Head, Block Probe, Block Ok, Block Fail, Block Join, PhiNode Result, Expr Obj, int TypeIndex);

	private sealed class InductionVar
	{
		public required PhiNode Phi { get; init; }

		public required long Init { get; init; }

		public required long Step { get; init; }
	}

	private readonly record struct FrameArg(TypeRef Type, bool ByValue, bool IsOut);

	private sealed class FrameSlot
	{
		public long Offset;

		public int Bytes;

		public bool IsFloat;

		public bool Conflict;

		public int Reads;

		public Var? Var;

		public List<(Block B, int Index, StoreStmt S)> Stores = new List<(Block, int, StoreStmt)>();

		public List<(Block B, int Index)> Loads = new List<(Block, int)>();

		public Expr? Subst;
	}

	private sealed class AddressTerms
	{
		public List<(Expr Expr, long Coeff)> Terms { get; } = new List<(Expr, long)>();

		public long Constant { get; set; }
	}

	private readonly record struct CopyPart(int Size, bool IsFloat);

	private static int _tempId;

	private static int _inductionId;

	private static int _loadPhiId;

	private const int SlotEscapeExtent = 128;

	private static readonly HashSet<string> CSharpKeywords = new HashSet<string>(StringComparer.Ordinal)
	{
		"abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
		"class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else", "enum",
		"event", "explicit", "extern", "false", "finally", "fixed", "float", "for", "foreach", "goto",
		"if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long", "namespace",
		"new", "null", "object", "operator", "out", "override", "params", "private", "protected", "public",
		"readonly", "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string",
		"struct", "switch", "this", "throw", "true", "try", "typeof", "uint", "ulong", "unchecked",
		"unsafe", "ushort", "using", "virtual", "void", "volatile", "while"
	};

	internal static Var NewTemp(CsType type)
	{
		int num = Interlocked.Increment(ref _tempId);
		return new Var(RegClass.Int, -5000 - num, 1)
		{
			Type = type
		};
	}

	private static (MethodInfo Method, GenericMethodInfo? Generic)? ManagedAt(LoweringContext ctx, ulong addr)
	{
		Il2CppProgram p = ctx.P;
		if (p.MethodByAddress.TryGetValue(addr, out var value))
		{
			return (p.Methods[value], null);
		}
		if (p.GenericByAddress.TryGetValue(addr, out GenericMethodInfo value2))
		{
			return (p.Methods[value2.MethodDefIndex], value2);
		}
		return null;
	}

	private static string? ImportAt(LoweringContext ctx, ulong addr)
	{
		Function function = ctx.Image.FunctionAt(addr);
		if (function != null && function.IsPlt && function.Addr == addr)
		{
			if (!function.Name.EndsWith("@plt", StringComparison.Ordinal))
			{
				return function.Name;
			}
			string name = function.Name;
			return name.Substring(0, name.Length - 4);
		}
		foreach (Symbol import in ctx.Image.Imports)
		{
			if (import.PltAddr == addr)
			{
				return import.Name;
			}
		}
		return null;
	}

	public static void ResolveDirectCalls(LoweringContext ctx)
	{
		foreach (Block item in new Cfg(ctx.Fn).Rpo)
		{
			int num = 0;
			while (num++ < 100000)
			{
				int num2 = item.Stmts.FindIndex((Stmt st) => st is CallStmt { Resolved: false } callStmt2 && callStmt2.Target is DirectTarget);
				if (num2 < 0)
				{
					break;
				}
				CallStmt callStmt = (CallStmt)item.Stmts[num2];
				ResolveDirect(ctx, item, num2, callStmt, ((DirectTarget)callStmt.Target).Address);
			}
		}
	}

	private static void ResolveDirect(LoweringContext ctx, Block b, int index, CallStmt c, ulong addr)
	{
		DecompilerEnvironment env = ctx.Env;
		ulong addr2 = env.Roles.Terminal(addr);
		(MethodInfo, GenericMethodInfo)? tuple = ManagedAt(ctx, addr) ?? ManagedAt(ctx, addr2);
		if (tuple.HasValue)
		{
			(MethodInfo, GenericMethodInfo) valueOrDefault = tuple.GetValueOrDefault();
			GenericMethodInfo genericMethodInfo = valueOrDefault.Item2;
			MethodSig methodSig = ctx.Model.Sig(valueOrDefault.Item1.Index, genericMethodInfo);
			List<ArgSlot> slots = ctx.Model.AssignArguments(methodSig);
			int num = ctx.Model.ArgumentRegisterCount(slots);
			if (num < 8 && num < c.RegArgs.Count && See(c.RegArgs[num]) is MethodSpecOf methodSpecOf)
			{
				GenericMethodInfo genericMethodInfo2 = env.GenericOf(methodSpecOf.SpecIndex);
				if (genericMethodInfo2 != null && genericMethodInfo2.MethodDefIndex == valueOrDefault.Item1.Index && (genericMethodInfo2.MethodArgs.Length != 0 || genericMethodInfo2.ClassArgs.Length != 0))
				{
					genericMethodInfo = genericMethodInfo2;
					methodSig = ctx.Model.Sig(valueOrDefault.Item1.Index, genericMethodInfo);
					slots = ctx.Model.AssignArguments(methodSig);
				}
			}
			List<Expr> args = BuildArgs(ctx, c, methodSig, slots);
			CallExpr call = new CallExpr(new ManagedTarget(valueOrDefault.Item1.Index, genericMethodInfo?.SpecIndex ?? (-1)), args, ReturnBits(ctx, methodSig));
			FinishCall(ctx, b, index, c, call, methodSig.Return);
			return;
		}
		RoleInfo roleInfo = env.Roles.Lookup(addr) ?? env.Roles.Lookup(addr2);
		if ((object)roleInfo == null || !LowerRuntimeCall(ctx, b, index, c, roleInfo))
		{
			if (IsWriteBarrier(ctx, b, c))
			{
				RemoveCall(ctx, b, c);
				return;
			}
			if ((object)roleInfo == null && ImportAt(ctx, addr) == null && IsArrayStoreCheck(ctx, b, c))
			{
				RemoveCall(ctx, b, c);
				return;
			}
			string text = ImportAt(ctx, addr) ?? ImportAt(ctx, addr2);
			CallTarget target = ((text != null) ? new NativeTarget(text) : (((object)roleInfo != null) ? ((CallTarget)new NativeTarget(roleInfo.Name)) : ((CallTarget)new DirectTarget(addr))));
			List<Expr> args2 = GuessArgs(ctx, c);
			FinishCall(ctx, b, index, c, new CallExpr(target, args2), null);
		}
	}

	private static bool IsWriteBarrier(LoweringContext ctx, Block b, CallStmt c)
	{
		int num = b.Stmts.IndexOf(c);
		if (num <= 0 || c.RegArgs.Count < 2)
		{
			return false;
		}
		int num2 = num - 1;
		while (num2 > 0 && b.Stmts[num2] is Assign)
		{
			num2--;
		}
		if (!(b.Stmts[num2] is StoreStmt { Bytes: 8, IsFloat: false } storeStmt))
		{
			return false;
		}
		if (!SameAddress(See(storeStmt.Address), See(c.RegArgs[0])))
		{
			return false;
		}
		Expr expr = See(c.RegArgs[1]);
		if (!SameValue(See(storeStmt.Value), expr))
		{
			return expr is Undef;
		}
		return true;
	}

	private static bool IsArrayStoreCheck(LoweringContext ctx, Block b, CallStmt c)
	{
		if (c.RegArgs.Count < 2)
		{
			return false;
		}
		if (See(c.RegArgs[1]) is Load { Bytes: 8 } load)
		{
			Expr addr = load.Addr;
			AddressTerms addressTerms = Decompose(addr);
			if (addressTerms.Terms.Count == 1 && addressTerms.Terms[0].Coeff == 1 && addressTerms.Terms[0].Expr is Load { Bytes: 8 } load2)
			{
				Expr arrayExpr = load2.Addr;
				int num = b.Stmts.IndexOf(c);
				for (int i = num + 1; i < b.Stmts.Count && i < num + 14 && !(b.Stmts[i] is CallStmt); i++)
				{
					if (b.Stmts[i] is StoreStmt storeStmt && Decompose(storeStmt.Address).Terms.Any<(Expr, long)>(((Expr Expr, long Coeff) t) => See(t.Expr).Equals(See(arrayExpr))))
					{
						return true;
					}
				}
				return false;
			}
			return false;
		}
		return false;
	}

	private static bool SameAddress(Expr a, Expr b)
	{
		if (a.Equals(b))
		{
			return true;
		}
		AddressTerms addressTerms = Decompose(a);
		AddressTerms db = Decompose(b);
		if (addressTerms.Constant != db.Constant || addressTerms.Terms.Count != db.Terms.Count)
		{
			return false;
		}
		return addressTerms.Terms.All<(Expr, long)>(((Expr Expr, long Coeff) t) => db.Terms.Any<(Expr, long)>(((Expr Expr, long Coeff) u) => u.Coeff == t.Coeff && u.Expr.Equals(t.Expr)));
	}

	private static bool SameValue(Expr a, Expr b)
	{
		return a.Equals(b);
	}

	private static int ReturnBits(LoweringContext ctx, MethodSig sig)
	{
		return sig.Return.Code switch
		{
			12 => 32, 
			13 => 64, 
			1 => 0, 
			_ => 64, 
		};
	}

	private static List<Expr> BuildArgs(LoweringContext ctx, CallStmt c, MethodSig sig, IReadOnlyList<ArgSlot> slots)
	{
		List<Expr> list = new List<Expr>();
		foreach (ArgSlot slot in slots)
		{
			ArgLoc loc = slot.Loc;
			if (!(loc is IntRegLoc intRegLoc))
			{
				if (!(loc is FloatRegLoc floatRegLoc))
				{
					if (!(loc is IndirectLoc indirectLoc))
					{
						if (!(loc is HfaLoc hfaLoc))
						{
							if (!(loc is IntPairLoc intPairLoc))
							{
								if (loc is StackLoc stackLoc)
								{
									StackLoc stackLoc2 = stackLoc;
									list.Add(TakeStackArgument(ctx, c, stackLoc2.Offset, slot.Type));
								}
								else
								{
									list.Add(new Undef());
								}
								continue;
							}
							IntPairLoc intPairLoc2 = intPairLoc;
							List<Expr> list2 = new List<Expr>();
							for (int i = 0; i < intPairLoc2.Count; i++)
							{
								list2.Add(Reg(intPairLoc2.FirstReg + i));
							}
							list.Add(new MakeStruct(ctx.Model.ToCs(slot.Type), list2));
						}
						else
						{
							HfaLoc hfaLoc2 = hfaLoc;
							List<Expr> list3 = new List<Expr>();
							for (int j = 0; j < hfaLoc2.Count; j++)
							{
								list3.Add(hfaLoc2.IsDouble ? Vec(hfaLoc2.FirstReg + j) : Scalar32(Vec(hfaLoc2.FirstReg + j)));
							}
							list.Add(CollapseStruct(new MakeStruct(ctx.Model.ToCs(slot.Type), list3)));
						}
					}
					else
					{
						IndirectLoc indirectLoc2 = indirectLoc;
						list.Add(Reg(indirectLoc2.Reg));
					}
				}
				else
				{
					FloatRegLoc floatRegLoc2 = floatRegLoc;
					list.Add((slot.Type.Code == 12) ? Scalar32(Vec(floatRegLoc2.Reg)) : Vec(floatRegLoc2.Reg));
				}
			}
			else
			{
				IntRegLoc intRegLoc2 = intRegLoc;
				if (slot.IsThis && (Reg(intRegLoc2.Reg) is Undef || IsStaleResult(ctx, Reg(intRegLoc2.Reg))) && ctx.ParamVars.Count > 0 && !ctx.Sig.IsStatic && ctx.Model.IsSubclassOf(ctx.Sig.DeclaringType, sig.DeclaringType))
				{
					list.Add(new VarRef(ctx.ParamVars[0]));
					continue;
				}
				IntRegLoc intRegLoc3 = intRegLoc;
				list.Add(Reg(intRegLoc3.Reg));
			}
		}
		return list;
		Expr Reg(int r)
		{
			if (r >= 8 || r >= c.RegArgs.Count)
			{
				return new Undef();
			}
			return c.RegArgs[r];
		}
		Expr Vec(int r)
		{
			if (8 + r >= c.RegArgs.Count || r >= 8)
			{
				return new Undef();
			}
			return c.RegArgs[8 + r];
		}
	}

	private static Expr Scalar32(Expr vec)
	{
		if (!(vec is Undef))
		{
			return Simplify.Fold(new Lane(vec, 0));
		}
		return vec;
	}

	private static bool IsStaleResult(LoweringContext ctx, Expr e)
	{
		Expr expr = See(e);
		ManagedTarget managedTarget = default(ManagedTarget);
		int num;
		bool flag;
		if (!(expr is ClassOf) && !(expr is TypeObjOf) && !(expr is MethodInfoOf) && !(expr is MethodSpecOf) && !(expr is FieldInfoOf) && !(expr is FConst))
		{
			if (expr is Const obj)
			{
				if (obj.Value != 0L)
				{
					return true;
				}
			}
			else if (expr is CallExpr { Target: ManagedTarget target })
			{
				switch (ctx.Model.Sig(target.MethodIndex).Return.Code)
				{
				case 14:
				case 18:
				case 20:
				case 21:
				case 28:
				case 29:
					flag = true;
					break;
				default:
					flag = false;
					break;
				}
				return !flag;
			}
			if (e is VarRef varRef)
			{
				Var var = varRef.Var;
				if (var != null && var.Def is Assign { Value: CallExpr value })
				{
					managedTarget = value.Target as ManagedTarget;
					num = (((object)managedTarget != null) ? 1 : 0);
					goto IL_010e;
				}
			}
			num = 0;
			goto IL_010e;
		}
		return true;
		IL_010e:
		flag = (byte)num != 0;
		if (flag)
		{
			bool flag2;
			switch (ctx.Model.Sig(managedTarget.MethodIndex).Return.Code)
			{
			case 14:
			case 18:
			case 20:
			case 21:
			case 28:
			case 29:
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = !flag2;
		}
		return flag;
	}

	private static Expr TakeStackArgument(LoweringContext ctx, CallStmt c, int offset, TypeRef type)
	{
		Block block = c.Block;
		if (block == null)
		{
			return new Undef();
		}
		int num = block.Stmts.IndexOf(c);
		long num2 = c.StackBase + offset;
		for (int num3 = num - 1; num3 >= 0; num3--)
		{
			Stmt stmt = block.Stmts[num3];
			if (stmt is CallStmt)
			{
				break;
			}
			if (stmt is StoreStmt storeStmt)
			{
				Expr address = storeStmt.Address;
				if (Simplify.Fold(address) is StackAddr stackAddr && stackAddr.Offset == num2)
				{
					block.Stmts.RemoveAt(num3);
					return storeStmt.Value;
				}
			}
		}
		ctx.Notes.Add("a stack-passed argument could not be located");
		return new Undef();
	}

	internal static Expr CollapseStruct(MakeStruct ms)
	{
		if (ms.Parts.Count > 0 && ms.Parts[0] is StructPart { Index: 0 } structPart)
		{
			bool flag = true;
			for (int i = 0; i < ms.Parts.Count && flag; i++)
			{
				flag = ms.Parts[i] is StructPart structPart2 && structPart2.Index == i && structPart2.Struct.Equals(structPart.Struct);
			}
			if (flag)
			{
				return structPart.Struct;
			}
		}
		return ms;
	}

	private static List<Expr> GuessArgs(LoweringContext ctx, CallStmt c)
	{
		int count = 0;
		for (int i = 0; i < 8 && i < c.RegArgs.Count; i++)
		{
			if (IsRealArgument(ctx, c.RegArgs[i]))
			{
				count = i + 1;
			}
		}
		return c.RegArgs.Take(count).ToList();
	}

	private static bool IsRealArgument(LoweringContext ctx, Expr e)
	{
		if (!(e is Undef))
		{
			if (e is VarRef varRef)
			{
				Var var = varRef.Var;
				if (ctx.ParamVars.Contains(var))
				{
					return true;
				}
				if (var.IsEntry)
				{
					return false;
				}
				if (var.Def is CallStmt)
				{
					return false;
				}
				return true;
			}
			return true;
		}
		return false;
	}

	private static void FinishCall(LoweringContext ctx, Block b, int index, CallStmt c, CallExpr call, TypeRef? ret)
	{
		List<Var> outputs = c.Outputs;
		int size;
		TypeLayout layout;
		Il2CppModel.PassKind passKind = ((ret != null) ? ctx.Model.Classify(ret, out size, out layout) : Il2CppModel.PassKind.Int);
		TypeLayout layout2 = null;
		if (ret != null)
		{
			ctx.Model.Classify(ret, out size, out layout2);
		}
		List<Stmt> list = new List<Stmt>();
		HashSet<Var> keep = new HashSet<Var>();
		if (ret == null)
		{
			Var var = Out(RegClass.Int, 0);
			if (var != null)
			{
				list.Add(new Assign(var, call)
				{
					Addr = c.Addr,
					Block = b
				});
				keep.Add(var);
			}
			else
			{
				list.Add(new ExprStmt(call)
				{
					Addr = c.Addr,
					Block = b
				});
			}
		}
		else
		{
			switch (passKind)
			{
			case Il2CppModel.PassKind.Void:
				list.Add(new ExprStmt(call)
				{
					Addr = c.Addr,
					Block = b
				});
				break;
			case Il2CppModel.PassKind.Float:
			case Il2CppModel.PassKind.Double:
			{
				Var var3 = Out(RegClass.Float, 0);
				if (var3 != null)
				{
					var3.Bits = ((passKind == Il2CppModel.PassKind.Float) ? 32 : 64);
					list.Add(new Assign(var3, call)
					{
						Addr = c.Addr,
						Block = b
					});
					keep.Add(var3);
				}
				else
				{
					list.Add(new ExprStmt(call)
					{
						Addr = c.Addr,
						Block = b
					});
				}
				break;
			}
			case Il2CppModel.PassKind.Hfa:
			{
				Var var6 = NewTemp(ctx.Model.ToCs(ret));
				list.Add(new Assign(var6, call)
				{
					Addr = c.Addr,
					Block = b
				});
				for (int j = 0; j < layout2.HfaCount; j++)
				{
					Var var7 = Out(RegClass.Float, j);
					if (var7 != null)
					{
						var7.Bits = (layout2.HfaDouble ? 64 : 32);
						list.Add(new Assign(var7, new StructPart(new VarRef(var6), j, layout2.HfaDouble))
						{
							Addr = c.Addr,
							Block = b
						});
						keep.Add(var7);
					}
				}
				break;
			}
			case Il2CppModel.PassKind.SmallStruct:
			{
				Var var4 = NewTemp(ctx.Model.ToCs(ret));
				list.Add(new Assign(var4, call)
				{
					Addr = c.Addr,
					Block = b
				});
				for (int i = 0; i < 2; i++)
				{
					Var var5 = Out(RegClass.Int, i);
					if (var5 != null)
					{
						list.Add(new Assign(var5, new StructPart(new VarRef(var4), i, IsDouble: false))
						{
							Addr = c.Addr,
							Block = b
						});
						keep.Add(var5);
					}
				}
				break;
			}
			case Il2CppModel.PassKind.LargeStruct:
			{
				StackLocal stackLocal = ((((c.RegArgs.Count > 16) ? Simplify.Fold(See(c.RegArgs[16])) : null) is StackAddr stackAddr) ? LocalFor(ctx, stackAddr.Offset, ret) : null);
				if (stackLocal != null)
				{
					list.Add(new Assign(stackLocal.Var, call)
					{
						Addr = c.Addr,
						Block = b
					});
				}
				else
				{
					list.Add(new ExprStmt(call)
					{
						Addr = c.Addr,
						Block = b
					});
				}
				break;
			}
			default:
			{
				Var var2 = Out(RegClass.Int, 0);
				if (var2 != null)
				{
					list.Add(new Assign(var2, call)
					{
						Addr = c.Addr,
						Block = b
					});
					keep.Add(var2);
				}
				else
				{
					list.Add(new ExprStmt(call)
					{
						Addr = c.Addr,
						Block = b
					});
				}
				break;
			}
			}
		}
		List<Var> list2 = outputs.Where((Var o) => !keep.Contains(o)).ToList();
		if (list2.Count > 0)
		{
			HashSet<Var> dead = list2.ToHashSet();
			foreach (Block block in ctx.Fn.Blocks)
			{
				foreach (Stmt stmt in block.Stmts)
				{
					if (stmt == c)
					{
						continue;
					}
					stmt.MapExprs((Expr e) => ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !dead.Contains(varRef.Var)) ? n : new Undef()));
				}
				foreach (PhiNode phi in block.Phis)
				{
					foreach (Block item in phi.Inputs.Keys.ToList())
					{
						phi.Inputs[item] = ExprUtil.Map(phi.Inputs[item], (Expr n) => (!(n is VarRef varRef) || !dead.Contains(varRef.Var)) ? n : new Undef());
					}
				}
			}
		}
		foreach (Stmt item2 in list)
		{
			if (item2 is Assign assign && assign.Dst.Name != "local")
			{
				assign.Dst.Def = assign;
			}
		}
		int index2 = b.Stmts.IndexOf(c);
		b.Stmts.RemoveAt(index2);
		b.Stmts.InsertRange(index2, list);
		if (c.NoReturn)
		{
			_ = list.Count;
			_ = 0;
		}
		Var? Out(RegClass cls, int reg)
		{
			return outputs.FirstOrDefault((Var o) => o.Class == cls && o.Reg == reg);
		}
	}

	private static bool LowerRuntimeCall(LoweringContext ctx, Block b, int index, CallStmt c, RoleInfo role)
	{
		switch (role.Role)
		{
		case RuntimeRole.ObjectNew:
			if (Arg(0) is ClassOf classOf3)
			{
				Var var4 = X();
				TypeRef t2 = ctx.P.TypeTable.Get(classOf3.TypeIndex);
				NewObject value5 = new NewObject(classOf3.TypeIndex);
				ReplaceWith(ctx, b, c, (var4 == null) ? ((Stmt)new ExprStmt(value5)) : ((Stmt)new Assign(var4, value5)), (var4 == null) ? null : var4, c.Outputs);
				if (var4 != null)
				{
					ctx.Types[var4] = ctx.Model.ToCs(t2);
				}
				return true;
			}
			break;
		case RuntimeRole.ClassInit:
			RemoveCall(ctx, b, c);
			return true;
		case RuntimeRole.WriteBarrier:
			RemoveCall(ctx, b, c);
			return true;
		case RuntimeRole.Throw:
		{
			int num = b.Stmts.IndexOf(c);
			ThrowStmt item = new ThrowStmt((c.RegArgs.Count > 0) ? c.RegArgs[0] : new Undef())
			{
				Addr = c.Addr,
				Block = b
			};
			b.Stmts.RemoveRange(num, b.Stmts.Count - num);
			b.Stmts.Add(item);
			CfgEdit.Relink(ctx.Fn);
			return true;
		}
		case RuntimeRole.Box:
			if (Arg(0) is ClassOf classOf2)
			{
				Var var2 = X();
				TypeRef typeRef = ctx.P.TypeTable.Get(classOf2.TypeIndex);
				int align;
				bool known;
				int val = ctx.Model.SizeOf(typeRef, out align, out known);
				byte code = typeRef.Code;
				known = (uint)(code - 12) <= 1u;
				bool isFloat = known;
				switch (typeRef.Code)
				{
				case 4:
				case 6:
				case 8:
				case 10:
					known = true;
					break;
				default:
					known = false;
					break;
				}
				bool signed = known;
				Expr value2 = new Load((c.RegArgs.Count > 1) ? c.RegArgs[1] : new Undef(), Math.Max(1, Math.Min(val, 8)), signed, isFloat);
				BoxOf value3 = new BoxOf(classOf2.TypeIndex, value2);
				ReplaceWith(ctx, b, c, (var2 == null) ? ((Stmt)new ExprStmt(value3)) : ((Stmt)new Assign(var2, value3)), var2, c.Outputs);
				return true;
			}
			break;
		case RuntimeRole.Unbox:
		{
			Var var3 = X();
			BoxedData value4 = new BoxedData((c.RegArgs.Count > 0) ? c.RegArgs[0] : new Undef());
			ReplaceWith(ctx, b, c, (var3 == null) ? ((Stmt)new ExprStmt(value4)) : ((Stmt)new Assign(var3, value4)), var3, c.Outputs);
			return true;
		}
		case RuntimeRole.ArrayNew:
			if (Arg(0) is ClassOf classOf)
			{
				Var var = X();
				TypeRef t = ctx.P.TypeTable.Get(classOf.TypeIndex);
				NewArray value = new NewArray(classOf.TypeIndex, (c.RegArgs.Count > 1) ? c.RegArgs[1] : new Const(0L));
				ReplaceWith(ctx, b, c, (var == null) ? ((Stmt)new ExprStmt(value)) : ((Stmt)new Assign(var, value)), var, c.Outputs);
				if (var != null)
				{
					ctx.Types[var] = ctx.Model.ToCs(t);
				}
				return true;
			}
			break;
		}
		return false;
		Expr Arg(int i)
		{
			if (i >= c.RegArgs.Count)
			{
				return new Undef();
			}
			return See(c.RegArgs[i]);
		}
		Var? X()
		{
			return c.Outputs.FirstOrDefault((Var o) => o.Class == RegClass.Int && o.Reg == 0);
		}
	}

	private static void RemoveCall(LoweringContext ctx, Block b, CallStmt c)
	{
		HashSet<Var> vars = c.Outputs.ToHashSet();
		b.Stmts.Remove(c);
		ReplaceUses(ctx, vars, new Undef());
	}

	private static void ReplaceWith(LoweringContext ctx, Block b, CallStmt c, Stmt replacement, Var? keepOthers, IEnumerable<Var> outputs)
	{
		replacement.Addr = c.Addr;
		replacement.Block = b;
		if (replacement is Assign assign)
		{
			assign.Dst.Def = assign;
		}
		int index = b.Stmts.IndexOf(c);
		b.Stmts[index] = replacement;
		HashSet<Var> vars = outputs.Where((Var o) => o != keepOthers).ToHashSet();
		ReplaceUses(ctx, vars, new Undef());
	}

	private static void ReplaceUses(LoweringContext ctx, HashSet<Var> vars, Expr replacement)
	{
		if (vars.Count == 0)
		{
			return;
		}
		foreach (Block block in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				stmt.MapExprs(Apply);
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Block item in phi.Inputs.Keys.ToList())
				{
					phi.Inputs[item] = Apply(phi.Inputs[item]);
				}
			}
		}
		Expr Apply(Expr e)
		{
			return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !vars.Contains(varRef.Var)) ? n : replacement);
		}
	}

	private static Expr Peel(Expr e, int depth = 8)
	{
		while (depth-- > 0)
		{
			Expr expr = e;
			if (!(expr is Trunc trunc))
			{
				if (!(expr is Ext ext))
				{
					if (!(expr is VarRef varRef))
					{
						break;
					}
					Var var = varRef.Var;
					if (var == null || !(var.Def is Assign assign) || ExprUtil.HasCall(assign.Value))
					{
						break;
					}
					e = assign.Value;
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

	private static void SplitOffset(Expr addr, out Expr baseExpr, out long off)
	{
		addr = Peel(addr);
		if (addr is Bin { Op: BinOp.Add, B: Const b } bin)
		{
			baseExpr = bin.A;
			off = b.Value;
		}
		else
		{
			baseExpr = addr;
			off = 0L;
		}
	}

	public static bool RecognizeCasts(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block item in ctx.Fn.Blocks.ToList())
		{
			if (ctx.Fn.Blocks.Contains(item) && item.Term is CondJump cj)
			{
				CastMatch castMatch = MatchClassTest(item, cj);
				if ((object)castMatch != null)
				{
					ApplyCast(ctx, castMatch);
					result = true;
				}
			}
		}
		return result;
	}

	private static CastMatch? MatchClassTest(Block probe, CondJump cj)
	{
		if (Peel(cj.Cond) is not Cmp { Cc: Cc.Hs or Cc.Lo } cmp)
		{
			return null;
		}
		bool num2 = cmp.Cc == Cc.Hs;
		Block block3 = (num2 ? cj.IfTrue : cj.IfFalse);
		Block block2 = (num2 ? cj.IfFalse : cj.IfTrue);
		if (!(Peel(cmp.A) is Load { Bytes: 1 } load) || !(Peel(cmp.B) is Load { Bytes: 1 } load2))
		{
			return null;
		}
		SplitOffset(load.Addr, out Expr baseExpr2, out long off);
		SplitOffset(load2.Addr, out Expr baseExpr3, out long off2);
		if (off != off2 || off == 0L || !(Peel(baseExpr3) is ClassOf classOf))
		{
			return null;
		}
		if (!(Peel(baseExpr2) is Load { Bytes: 8 } load3))
		{
			return null;
		}
		SplitOffset(load3.Addr, out Expr baseExpr, out long off3);
		if (off3 != 0L || baseExpr is Const)
		{
			return null;
		}
		if (block3.Preds.Count != 1 || !(block3.Term is Jump jump))
		{
			return null;
		}
		Block target = jump.Target;
		PhiNode? phiNode = null;
		foreach (PhiNode phi4 in target.Phis)
		{
			if (phi4.Inputs.TryGetValue(block3, out Expr value2) && Peel(value2) is Select { IfFalse: Const { Value: 0L } } obj3 && obj3.IfTrue.Equals(baseExpr) && Peel(obj3.Cond) is Cmp { Cc: Cc.Eq } cmp3 && ((Peel(cmp3.A) is ClassOf classOf2 && classOf2.TypeIndex == classOf.TypeIndex) || (Peel(cmp3.B) is ClassOf classOf3 && classOf3.TypeIndex == classOf.TypeIndex)))
			{
				phiNode = phi4;
				break;
			}
		}
		if (phiNode == null)
		{
			return null;
		}
		bool flag2 = block2 == target;
		if (!flag2 && (block2.Phis.Count != 0 || block2.Stmts.Count != 1 || !(block2.Term is Jump jump2) || jump2.Target != target))
		{
			return null;
		}
		if (!phiNode.Inputs.TryGetValue(flag2 ? probe : block2, out Expr value3) || !(Peel(value3) is Const { Value: 0L }))
		{
			return null;
		}
		Block head = probe;
		if (probe.Preds.Count == 1 && probe.Preds[0] != probe && probe.Preds[0].Term is CondJump condJump
			&& Peel(condJump.Cond) is Cmp { Cc: Cc.Eq or Cc.Ne } cmp2
			&& ((cmp2.A.Equals(baseExpr) && Peel(cmp2.B) is Const { Value: 0L }) || (cmp2.B.Equals(baseExpr) && Peel(cmp2.A) is Const { Value: 0L })))
		{
			Block block = ((cmp2.Cc == Cc.Eq) ? condJump.IfTrue : condJump.IfFalse);
			if (((cmp2.Cc == Cc.Eq) ? condJump.IfFalse : condJump.IfTrue) == probe && (block == block2 || block == target))
			{
				head = probe.Preds[0];
			}
		}
		if (!flag2 && block2.Preds.Any((Block p) => p != head && p != probe))
		{
			return null;
		}
		HashSet<Block> hashSet = new HashSet<Block> { probe, block3 };
		HashSet<Var> defined = new HashSet<Var>();
		foreach (Block item in hashSet)
		{
			foreach (Stmt stmt in item.Stmts)
			{
				foreach (Var item2 in stmt.Defs())
				{
					defined.Add(item2);
				}
			}
		}
		foreach (Block item3 in hashSet)
		{
			foreach (PhiNode phi in item3.Phis)
			{
				defined.Add(phi.Dst);
			}
		}
		if (defined.Count > 0)
		{
			bool escapes = false;
			foreach (Block item4 in AllReachable(target).Concat(AllReachable(block2)).Distinct())
			{
				if (hashSet.Contains(item4))
				{
					continue;
				}
				foreach (Stmt stmt2 in item4.Stmts)
				{
					foreach (Expr item5 in stmt2.Operands())
					{
						ExprUtil.Visit(item5, delegate(Expr n)
						{
							if (n is VarRef varRef && defined.Contains(varRef.Var))
							{
								escapes = true;
							}
						});
					}
				}
				foreach (PhiNode phi2 in item4.Phis)
				{
					foreach (var (block5, e) in phi2.Inputs)
					{
						if ((phi2 == phiNode && block5 == block3) || hashSet.Contains(block5))
						{
							continue;
						}
						ExprUtil.Visit(e, delegate(Expr n)
						{
							if (n is VarRef varRef && defined.Contains(varRef.Var))
							{
								escapes = true;
							}
						});
					}
				}
			}
			if (escapes)
			{
				return null;
			}
		}
		foreach (PhiNode phi3 in target.Phis)
		{
			if (phi3 == phiNode)
			{
				continue;
			}
			Expr expr2 = null;
			Block[] array = new Block[4] { block3, probe, block2, head };
			foreach (Block block6 in array)
			{
				if (phi3.Inputs.TryGetValue(block6, out Expr value) && !(block6 == block2 && flag2))
				{
					if ((object)expr2 != null && !expr2.Equals(value))
					{
						return null;
					}
					expr2 = value;
				}
			}
		}
		return new CastMatch(head, probe, block3, block2, target, phiNode, baseExpr, classOf.TypeIndex);
	}

	private static IEnumerable<Block> AllReachable(Block start)
	{
		HashSet<Block> seen = new HashSet<Block>();
		Stack<Block> stack = new Stack<Block>();
		stack.Push(start);
		while (stack.Count > 0)
		{
			Block b = stack.Pop();
			if (!seen.Add(b))
			{
				continue;
			}
			yield return b;
			foreach (Block succ in b.Succs)
			{
				stack.Push(succ);
			}
		}
	}

	private static void ApplyCast(LoweringContext ctx, CastMatch m)
	{
		IrFunction fn = ctx.Fn;
		Var var = NewTemp(ctx.Model.ToCs(ctx.P.TypeTable.Get(m.TypeIndex)));
		Assign item = (Assign)(var.Def = new Assign(var, new IsInstOf(m.Obj, m.TypeIndex, Throwing: false))
		{
			Addr = (m.Head.Term?.Addr ?? 0),
			Block = m.Head
		});
		bool flag = m.Fail == m.Join;
		foreach (PhiNode phi in m.Join.Phis)
		{
			if (phi == m.Result)
			{
				phi.Inputs.Remove(m.Ok);
				phi.Inputs.Remove(m.Probe);
				if (!flag)
				{
					phi.Inputs.Remove(m.Fail);
				}
				phi.Inputs[m.Head] = new VarRef(var);
				continue;
			}
			Expr expr = null;
			Block[] array = new Block[4] { m.Ok, m.Probe, m.Fail, m.Head };
			foreach (Block block in array)
			{
				if (phi.Inputs.TryGetValue(block, out Expr value) && !(block == m.Fail && flag) && (object)expr == null)
				{
					expr = value;
				}
			}
			phi.Inputs.Remove(m.Ok);
			phi.Inputs.Remove(m.Probe);
			if (!flag)
			{
				phi.Inputs.Remove(m.Fail);
			}
			if ((object)expr != null)
			{
				phi.Inputs[m.Head] = expr;
			}
		}
		m.Head.Stmts.Insert(m.Head.Stmts.Count - 1, item);
		CfgEdit.SetTerminator(fn, m.Head, new Jump(m.Join));
		CfgEdit.PruneUnreachable(fn);
	}

	public static bool FoldConstantLoads(LoweringContext ctx)
	{
		bool changed = false;
		DecompilerEnvironment env = ctx.Env;
		foreach (Block block in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				stmt.MapExprs((Expr e) => ExprUtil.Map(e, Rewrite));
			}
		}
		return changed;
		Expr Rewrite(Expr e)
		{
			if (!(e is Load { Addr: Const addr } load))
			{
				return e;
			}
			ulong value = (ulong)addr.Value;
			if (load.Bytes == 8 && !load.IsFloat)
			{
				if (env.Image.Relocations.TryGet(value, out var value2))
				{
					changed = true;
					return new Const((long)value2);
				}
				if (env.Slots.TryGetValue(value, out (Il2CppProgram.UsageKind, int) value3))
				{
					changed = true;
					return UsageExpr(env, value3.Item1, value3.Item2);
				}
			}
			Expr expr = ReadOnlyConstant(env.Image, value, load);
			if ((object)expr != null)
			{
				changed = true;
				return expr;
			}
			return e;
		}
	}

	private static Expr UsageExpr(DecompilerEnvironment env, Il2CppProgram.UsageKind kind, int index)
	{
		return kind switch
		{
			Il2CppProgram.UsageKind.TypeInfo => new ClassOf(index), 
			Il2CppProgram.UsageKind.Type => new TypeObjOf(index), 
			Il2CppProgram.UsageKind.MethodDef => new MethodInfoOf(index), 
			Il2CppProgram.UsageKind.MethodRef => new MethodSpecOf(index), 
			Il2CppProgram.UsageKind.FieldInfo => new FieldInfoOf(index), 
			Il2CppProgram.UsageKind.StringLiteral => new StringLit(env.StringLiteral(index)), 
			_ => new Const(0L), 
		};
	}

	private static Expr? ReadOnlyConstant(BinaryImage image, ulong addr, Load load)
	{
		int bytes = load.Bytes;
		if (((uint)(bytes - 1) > 1u && bytes != 4 && bytes != 8) || 1 == 0)
		{
			return null;
		}
		Section section = image.SectionAt(addr);
		if ((object)section == null || section.Flags.Contains('W') || section.IsExec || !section.HasFileData)
		{
			return null;
		}
		if (image.Relocations.TryGet(addr, out var _))
		{
			return null;
		}
		ReadOnlyMemory<byte>? readOnlyMemory = image.ReadAt(addr, load.Bytes);
		if (readOnlyMemory.HasValue)
		{
			ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
			if (valueOrDefault.Length >= load.Bytes)
			{
				ReadOnlySpan<byte> span = valueOrDefault.Span;
				if (load.IsFloat)
				{
					if (load.Bytes == 4)
					{
						return new FConst(BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(span)), IsDouble: false);
					}
					if (load.Bytes == 8)
					{
						return new FConst(BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(span)), IsDouble: true);
					}
					return null;
				}
				return new Const(load.Bytes switch
				{
					1 => load.Signed ? ((long)(sbyte)span[0]) : ((long)span[0]), 
					2 => load.Signed ? ((long)BinaryPrimitives.ReadInt16LittleEndian(span)) : ((long)BinaryPrimitives.ReadUInt16LittleEndian(span)), 
					4 => load.Signed ? ((long)BinaryPrimitives.ReadInt32LittleEndian(span)) : ((long)BinaryPrimitives.ReadUInt32LittleEndian(span)), 
					_ => BinaryPrimitives.ReadInt64LittleEndian(span), 
				});
			}
		}
		return null;
	}

	public static bool RemoveGuards(LoweringContext ctx)
	{
		IrFunction fn = ctx.Fn;
		bool result = false;
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (Block item in fn.Blocks.ToList())
			{
				if (!(item.Term is CondJump condJump))
				{
					continue;
				}
				Block keep = null;
				if (IsRedundantTest(condJump))
				{
					CfgEdit.SetTerminator(fn, item, new Jump(condJump.IfTrue));
					flag = (result = true);
					continue;
				}
				bool flag2 = false;
				if (IsInitGuard(ctx, condJump, out keep) || IsClassInitGuard(ctx, condJump, out keep) || (flag2 = IsImplicitThrow(ctx, condJump, out keep)))
				{
					if (flag2)
					{
						RemoveOrphanedCheckHelpers(ctx, condJump.Cond);
					}
					CfgEdit.SetTerminator(fn, item, new Jump(keep));
					flag = (result = true);
				}
			}
			if (flag)
			{
				CfgEdit.PruneUnreachable(fn);
			}
		}
		return result;
	}

	public static bool RemoveRedundantTests(LoweringContext ctx)
	{
		bool result = false;
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (Block item in ctx.Fn.Blocks.ToList())
			{
				if (item.Term is CondJump condJump && IsRedundantTest(condJump))
				{
					CfgEdit.SetTerminator(ctx.Fn, item, new Jump(condJump.IfTrue));
					flag = (result = true);
				}
			}
			if (flag)
			{
				CfgEdit.PruneUnreachable(ctx.Fn);
			}
		}
		return result;
	}

	private static bool IsRedundantTest(CondJump cj)
	{
		Block ifTrue = cj.IfTrue;
		Block ifFalse = cj.IfFalse;
		if (ifTrue == ifFalse || ifTrue.Phis.Count != 0 || ifFalse.Phis.Count != 0 || ifTrue.Stmts.Count != 1 || ifFalse.Stmts.Count != 1 || ifTrue.Preds.Count != 1 || ifFalse.Preds.Count != 1)
		{
			return false;
		}
		if (!(ifTrue.Term is CondJump condJump) || !(ifFalse.Term is CondJump condJump2))
		{
			return false;
		}
		if (condJump.IfTrue == condJump2.IfTrue && condJump.IfFalse == condJump2.IfFalse && condJump.Cond.Equals(condJump2.Cond))
		{
			return true;
		}
		if (condJump.IfTrue == condJump2.IfFalse && condJump.IfFalse == condJump2.IfTrue && condJump.Cond.Equals(Simplify.Fold(new BoolNot(condJump2.Cond))))
		{
			return true;
		}
		return false;
	}

	private static bool IsInitGuard(LoweringContext ctx, CondJump cj, out Block? keep)
	{
		keep = null;
		(Block, Block)[] array = new(Block, Block)[2]
		{
			(cj.IfFalse, cj.IfTrue),
			(cj.IfTrue, cj.IfFalse)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (block, block2) = array[i];
			if (block.Preds.Count != 1 || !(block.Term is Jump jump) || jump.Target != block2)
			{
				continue;
			}
			ulong? num = FlagAddress(See(cj.Cond));
			if (!num.HasValue)
			{
				continue;
			}
			bool flag = false;
			bool flag2 = true;
			foreach (Stmt item in block.Stmts.Take(block.Stmts.Count - 1))
			{
				if (item is StoreStmt { Address: Const address, Value: Const value } && value.Value == 1 && (long?)address.Value == (long?)num)
				{
					flag = true;
					continue;
				}
				if (item is CallStmt callStmt)
				{
					if (callStmt.Target is DirectTarget)
					{
						goto IL_0182;
					}
				}
				else if (item is Assign || item is ExprStmt || (item is StoreStmt storeStmt2 && storeStmt2.Address is StackAddr))
				{
					goto IL_0182;
				}
				bool flag3 = false;
				goto IL_018a;
				IL_0182:
				flag3 = true;
				goto IL_018a;
				IL_018a:
				if (!flag3)
				{
					flag2 = false;
				}
			}
			if (flag && flag2)
			{
				keep = block2;
				return true;
			}
		}
		return false;
	}

	private static ulong? FlagAddress(Expr cond)
	{
		ulong? found = null;
		ExprUtil.Visit(cond, delegate(Expr n)
		{
			if (n is Load { Addr: Const addr, Bytes: 1 })
			{
				found = (ulong)addr.Value;
			}
		});
		return found;
	}

	private static bool IsClassInitGuard(LoweringContext ctx, CondJump cj, out Block? keep)
	{
		keep = null;
		(Block, Block)[] array = new(Block, Block)[2]
		{
			(cj.IfFalse, cj.IfTrue),
			(cj.IfTrue, cj.IfFalse)
		};
		for (int i = 0; i < array.Length; i++)
		{
			(Block, Block) tuple = array[i];
			Block item = tuple.Item1;
			Block item2 = tuple.Item2;
			if (item.Preds.Count != 1 || !(item.Term is Jump jump) || jump.Target != item2)
			{
				continue;
			}
			List<Stmt> list = item.Stmts.Take(item.Stmts.Count - 1).ToList();
			if (list.Count != 1 || !(list[0] is CallStmt { Target: DirectTarget target } callStmt))
			{
				continue;
			}
			bool num = ctx.Env.Roles.RoleOf(target.Address) == RuntimeRole.ClassInit;
			Expr arg0 = ((callStmt.RegArgs.Count > 0) ? See(callStmt.RegArgs[0]) : null);
			bool testsClass = false;
			ExprUtil.Visit(See(cj.Cond), delegate(Expr n)
			{
				if (n is Load { Addr: Bin { Op: BinOp.Add } addr })
				{
					Expr a = addr.A;
					if (addr.B is Const && (object)arg0 != null && a.Equals(arg0))
					{
						testsClass = true;
					}
				}
				if (n is Load load2)
				{
					Expr addr2 = load2.Addr;
					if ((object)arg0 != null && addr2.Equals(arg0))
					{
						testsClass = true;
					}
				}
			});
			if (num || testsClass)
			{
				keep = item2;
				return true;
			}
		}
		return false;
	}

	private static bool IsImplicitThrow(LoweringContext ctx, CondJump cj, out Block? keep)
	{
		keep = null;
		(Block, Block)[] array = new(Block, Block)[2]
		{
			(cj.IfTrue, cj.IfFalse),
			(cj.IfFalse, cj.IfTrue)
		};
		for (int i = 0; i < array.Length; i++)
		{
			var (b, block) = array[i];
			if (IsImplicitThrowBlock(ctx, b) && !IsImplicitThrowBlock(ctx, block))
			{
				keep = block;
				return true;
			}
		}
		return false;
	}

	private static bool IsImplicitThrowBlock(LoweringContext ctx, Block b)
	{
		List<Stmt> list = b.Stmts.Where((Stmt s) => !(s is Terminator)).ToList();
		if (list.Count == 0 || !(b.Term is Unreachable))
		{
			return false;
		}
		if (!list.All((Stmt s) => s is CallStmt callStmt2 && callStmt2.Target is DirectTarget))
		{
			return false;
		}
		if (!(list[list.Count - 1] is CallStmt { NoReturn: not false, Target: DirectTarget target }))
		{
			return false;
		}
		foreach (CallStmt item in list)
		{
			ulong address = ((DirectTarget)item.Target).Address;
			if (ManagedAt(ctx, address).HasValue || ManagedAt(ctx, ctx.Env.Roles.Terminal(address)).HasValue)
			{
				return false;
			}
			RuntimeRole runtimeRole = ctx.Env.Roles.RoleOf(address);
			if ((uint)(runtimeRole - 1) <= 1u)
			{
				return false;
			}
		}
		if (list.Count == 1)
		{
			return ctx.Env.Roles.RoleOf(target.Address) != RuntimeRole.Throw;
		}
		return true;
	}

	private static void RemoveOrphanedCheckHelpers(LoweringContext ctx, Expr condition)
	{
		HashSet<Var> vars = new HashSet<Var>();
		ExprUtil.Visit(condition, delegate(Expr n)
		{
			if (n is VarRef varRef)
			{
				vars.Add(varRef.Var);
			}
		});
		foreach (Var v in vars)
		{
			Stmt def = v.Def;
			if (!(def is CallStmt { Target: DirectTarget target } callStmt))
			{
				continue;
			}
			Block block = def.Block;
			if (block == null || ManagedAt(ctx, target.Address).HasValue || ctx.Env.Roles.RoleOf(target.Address) != RuntimeRole.None)
			{
				continue;
			}
			int uses = 0;
			foreach (Block block2 in ctx.Fn.Blocks)
			{
				foreach (Stmt stmt in block2.Stmts)
				{
					foreach (Expr item in stmt.Operands())
					{
						ExprUtil.Visit(item, delegate(Expr n)
						{
							if (n is VarRef varRef && varRef.Var == v)
							{
								uses++;
							}
						});
					}
				}
				foreach (PhiNode phi in block2.Phis)
				{
					foreach (Expr value in phi.Inputs.Values)
					{
						ExprUtil.Visit(value, delegate(Expr n)
						{
							if (n is VarRef varRef && varRef.Var == v)
							{
								uses++;
							}
						});
					}
				}
			}
			if (uses <= 1)
			{
				block.Stmts.Remove(callStmt);
			}
		}
	}

	public static bool ResolveInterfaceDispatch(LoweringContext ctx)
	{
		IrFunction fn = ctx.Fn;
		bool result = false;
		bool flag = true;
		while (flag)
		{
			flag = false;
			Cfg cfg = new Cfg(fn);
			foreach (Block j in cfg.Rpo)
			{
				foreach (PhiNode item in j.Phis.ToList())
				{
					if (item.Inputs.Count != 2)
					{
						continue;
					}
					Block iDom = j.IDom;
					if (iDom == null || iDom == j)
					{
						continue;
					}
					CallStmt slow = null;
					foreach (KeyValuePair<Block, Expr> input in item.Inputs)
					{
						input.Deconstruct(out var _, out var value);
						if (value is VarRef varRef)
						{
							Var var = varRef.Var;
							if (var != null && var.Def is CallStmt callStmt && callStmt.Target is DirectTarget && !callStmt.NoReturn && callStmt.RegArgs.Count >= 3 && See(callStmt.RegArgs[1]) is ClassOf && See(callStmt.RegArgs[2]) is Const { Value: var value2 } && value2 >= 0 && value2 < 4096 && IsSlowDispatchCall(ctx, callStmt))
							{
								slow = callStmt;
							}
						}
					}
					if (slow == null || !OnlyLoadedFrom(fn, item.Dst))
					{
						continue;
					}
					HashSet<Block> region = new HashSet<Block>();
					foreach (Block item2 in cfg.Rpo)
					{
						if (item2 != iDom && item2 != j && cfg.Dominates(iDom, item2) && Reaches(item2, j, cfg, iDom))
						{
							region.Add(item2);
						}
					}
					if (region.Count == 0 || !region.Contains(slow.Block) || region.Any((Block b) => b.Succs.Any((Block s) => s != j && !region.Contains(s))) || region.SelectMany((Block b) => b.Stmts).Any((Stmt s) => ((s is StoreStmt || s is AsmStmt) ? true : false) || (s is CallStmt callStmt2 && callStmt2 != slow)))
					{
						continue;
					}
					Expr expr = slow.RegArgs[0];
					if (expr is VarRef varRef2)
					{
						Var var2 = varRef2.Var;
						if (IsDefinedIn(var2, region))
						{
							continue;
						}
					}
					ClassOf classOf = (ClassOf)See(slow.RegArgs[1]);
					int slot = (int)((Const)See(slow.RegArgs[2])).Value;
					CfgEdit.SetTerminator(fn, iDom, new Jump(j));
					CfgEdit.PruneUnreachable(fn);
					j.Phis.Remove(item);
					Assign assign = new Assign(item.Dst, new InterfaceInvokeData(expr, classOf.TypeIndex, slot))
					{
						Block = j,
						Addr = j.Addr
					};
					item.Dst.PhiDef = null;
					item.Dst.Def = assign;
					j.Stmts.Insert(0, assign);
					flag = (result = true);
					break;
				}
				if (flag)
				{
					break;
				}
			}
		}
		return result;
	}

	private static bool IsSlowDispatchCall(LoweringContext ctx, CallStmt cs)
	{
		return true;
	}

	private static bool IsDefinedIn(Var v, HashSet<Block> blocks)
	{
		Block block = v.Def?.Block;
		if (block == null || !blocks.Contains(block))
		{
			PhiNode pd = v.PhiDef;
			if (pd != null)
			{
				return blocks.Any((Block b) => b.Phis.Contains(pd));
			}
			return false;
		}
		return true;
	}

	private static bool Reaches(Block from, Block target, Cfg cfg, Block within)
	{
		HashSet<Block> hashSet = new HashSet<Block>();
		Stack<Block> stack = new Stack<Block>();
		stack.Push(from);
		while (stack.Count > 0)
		{
			Block block = stack.Pop();
			if (block == target)
			{
				return true;
			}
			if (!hashSet.Add(block))
			{
				continue;
			}
			foreach (Block succ in block.Succs)
			{
				if (succ == target || (succ != within && cfg.Dominates(within, succ)))
				{
					stack.Push(succ);
				}
			}
		}
		return false;
	}

	private static bool OnlyLoadedFrom(IrFunction fn, Var v)
	{
		bool ok = true;
		int uses = 0;
		foreach (Block block in fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				foreach (Expr item in stmt.Operands())
				{
					Check(item);
					int total = 0;
					ExprUtil.Visit(item, delegate(Expr n)
					{
						if (n is VarRef varRef && varRef.Var == v)
						{
							total++;
						}
					});
					int loads = 0;
					ExprUtil.Visit(item, delegate(Expr n)
					{
						if (!(n is Load load))
						{
							return;
						}
						Expr addr = load.Addr;
						if (addr is VarRef varRef)
						{
							Var var = varRef.Var;
							if (var == v)
							{
								goto IL_0091;
							}
						}
						if (!(addr is Bin { Op: BinOp.Add, A: VarRef a } bin))
						{
							return;
						}
						Var var2 = a.Var;
						if (!(bin.B is Const obj) || obj.Value != 8 || var2 != v)
						{
							return;
						}
						goto IL_0091;
						IL_0091:
						loads++;
					});
					if (total != loads)
					{
						ok = false;
					}
				}
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Expr value in phi.Inputs.Values)
				{
					ExprUtil.Visit(value, delegate(Expr n)
					{
						if (n is VarRef varRef && varRef.Var == v)
						{
							ok = false;
						}
					});
				}
			}
		}
		if (ok)
		{
			return uses > 0;
		}
		return false;
		void Check(Expr e)
		{
			ExprUtil.Visit(e, delegate(Expr n)
			{
				if (!(n is Load load))
				{
					return;
				}
				Expr addr = load.Addr;
				if (addr is VarRef varRef)
				{
					Var var = varRef.Var;
					if (var == v)
					{
						goto IL_0087;
					}
				}
				if (!(addr is Bin { Op: BinOp.Add, A: VarRef a } bin))
				{
					return;
				}
				Var var2 = a.Var;
				if (!(bin.B is Const obj) || obj.Value != 8 || var2 != v)
				{
					return;
				}
				goto IL_0087;
				IL_0087:
				uses++;
			});
		}
	}

	private static InductionVar? ParseInduction(PhiNode phi, List<Block> back)
	{
		long? num = null;
		long? num2 = null;
		foreach (var (item, expr2) in phi.Inputs)
		{
			if (back.Contains(item))
			{
				long? num3 = StepOf(expr2, phi.Dst);
				if (!num3.HasValue || (num2.HasValue && num2 != num3))
				{
					return null;
				}
				num2 = num3;
			}
			else
			{
				if (!(Peel(expr2) is Const obj) || (num.HasValue && num != obj.Value))
				{
					return null;
				}
				num = obj.Value;
			}
		}
		if (!num.HasValue || !num2.HasValue || num2 == 0)
		{
			return null;
		}
		return new InductionVar
		{
			Phi = phi,
			Init = num.Value,
			Step = num2.Value
		};
	}

	private static long? StepOf(Expr input, Var self)
	{
		input = StripWidthConversions(input);
		if (input is VarRef varRef)
		{
			Var var = varRef.Var;
			if (var != null && var.Def is Assign assign)
			{
				input = StripWidthConversions(assign.Value);
			}
		}
		if (input is Bin { Op: BinOp.Add, B: Const b } bin && StripWidthConversions(bin.A) is VarRef varRef2 && varRef2.Var == self)
		{
			return b.Value;
		}
		if (input is Bin { Op: BinOp.Sub, B: Const b2 } bin2 && StripWidthConversions(bin2.A) is VarRef varRef3 && varRef3.Var == self)
		{
			return -b2.Value;
		}
		return null;
	}

	public static bool NormalizeInductionVars(LoweringContext ctx)
	{
		IrFunction fn = ctx.Fn;
		bool result = false;
		Cfg cfg = new Cfg(fn);
		foreach (Block h in fn.Blocks.ToList())
		{
			if (h.Phis.Count == 0)
			{
				continue;
			}
			List<Block> list = h.Preds.Where((Block p) => cfg.Dominates(h, p)).ToList();
			if (list.Count == 0)
			{
				continue;
			}
			List<InductionVar> list2 = new List<InductionVar>();
			foreach (PhiNode phi in h.Phis)
			{
				if (phi.Dst.Class == RegClass.Int)
				{
					InductionVar inductionVar = ParseInduction(phi, list);
					if (inductionVar != null)
					{
						list2.Add(inductionVar);
					}
				}
			}
			if (list2.Count == 0)
			{
				continue;
			}
			Dictionary<Var, Expr> replace = new Dictionary<Var, Expr>();
			foreach (InductionVar v in list2)
			{
				if (v.Init == 0L && list2.Count((InductionVar o) => o.Init == 0L && o.Step == v.Step) <= 1 && Math.Abs(v.Step) == 1)
				{
					continue;
				}
				InductionVar inductionVar2 = list2.FirstOrDefault((InductionVar o) => o != v && o.Init == 0L && Math.Abs(o.Step) == 1 && v.Step % o.Step == 0L && !replace.ContainsKey(o.Phi.Dst));
				Expr expr;
				long num;
				if (inductionVar2 != null)
				{
					expr = new VarRef(inductionVar2.Phi.Dst);
					num = v.Step / inductionVar2.Step;
				}
				else
				{
					if (v.Init == 0L || Math.Abs(v.Step) != 1)
					{
						continue;
					}
					Var var = new Var(RegClass.Int, -9000 - Interlocked.Increment(ref _inductionId), 1)
					{
						Bits = 64
					};
					PhiNode phiNode = new PhiNode(var, v.Phi.Arch);
					foreach (var (block2, _) in v.Phi.Inputs)
					{
						phiNode.Inputs[block2] = (list.Contains(block2) ? ((Expr)new Bin(BinOp.Add, new VarRef(var), new Const(v.Step))) : ((Expr)new Const(0L)));
					}
					h.Phis.Add(phiNode);
					expr = new VarRef(var);
					num = 1L;
				}
				Expr expr3 = ((num == 1) ? expr : new Bin(BinOp.Mul, expr, new Const(num)));
				if (v.Init != 0L)
				{
					expr3 = new Bin(BinOp.Add, expr3, new Const(v.Init));
				}
				replace[v.Phi.Dst] = expr3;
			}
			if (replace.Count == 0)
			{
				continue;
			}
			foreach (Block block3 in fn.Blocks)
			{
				foreach (Stmt stmt in block3.Stmts)
				{
					stmt.MapExprs(Apply);
				}
				foreach (PhiNode phi2 in block3.Phis)
				{
					if (replace.ContainsKey(phi2.Dst))
					{
						continue;
					}
					foreach (Block item in phi2.Inputs.Keys.ToList())
					{
						phi2.Inputs[item] = Apply(phi2.Inputs[item]);
					}
				}
			}
			result = true;
			Expr Apply(Expr e)
			{
				Expr value;
				return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !replace.TryGetValue(varRef.Var, out value)) ? n : value);
			}
		}
		return result;
	}

	public static bool SplitLoadPhis(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block block2 in ctx.Fn.Blocks)
		{
			foreach (PhiNode item5 in block2.Phis.ToList())
			{
				PhiNode phi = item5;
				if (phi.Dst.Class != RegClass.Int || phi.Inputs.Count < 2 || !phi.Inputs.Values.All((Expr i) => Peel(i) is Const))
				{
					continue;
				}
				List<(int Bytes, bool Signed, bool IsFloat)> shapes = new List<(int, bool, bool)>();
				int mentions = 0;
				int asAddress = 0;
				foreach (Block block3 in ctx.Fn.Blocks)
				{
					foreach (Stmt stmt in block3.Stmts)
					{
						foreach (Expr item6 in stmt.Operands())
						{
							if (!(stmt is CallStmt callStmt) || callStmt.RegArgs.Count <= 16 || (object)item6 != callStmt.RegArgs[16])
							{
								Count(item6);
							}
						}
					}
					foreach (PhiNode phi2 in block3.Phis)
					{
						foreach (Expr value2 in phi2.Inputs.Values)
						{
							Count(value2);
						}
					}
				}
				if (asAddress == 0 || mentions != asAddress || shapes.Count > 2)
				{
					continue;
				}
				Dictionary<(int, bool, bool), Var> replacements = new Dictionary<(int, bool, bool), Var>();
				foreach (var item7 in shapes)
				{
					(int Bytes, bool Signed, bool IsFloat) tuple = item7;
					int item = tuple.Bytes;
					bool item2 = tuple.Signed;
					bool item3 = tuple.IsFloat;
					Var var = (item3 ? new Var(RegClass.Float, -9500 - Interlocked.Increment(ref _loadPhiId), 1)
					{
						Bits = item * 8
					} : new Var(RegClass.Int, -9500 - Interlocked.Increment(ref _loadPhiId), 1)
					{
						Bits = Math.Min(item * 8, 64)
					});
					PhiNode phiNode = new PhiNode(var, phi.Arch);
					foreach (var (key, e) in phi.Inputs)
					{
						phiNode.Inputs[key] = new Load(Peel(e), item, item2, item3);
					}
					block2.Phis.Add(phiNode);
					replacements[item7] = var;
				}
				foreach (Block block4 in ctx.Fn.Blocks)
				{
					foreach (Stmt stmt2 in block4.Stmts)
					{
						stmt2.MapExprs(Rewrite);
					}
					foreach (PhiNode phi3 in block4.Phis)
					{
						if (replacements.ContainsValue(phi3.Dst))
						{
							continue;
						}
						foreach (Block item8 in phi3.Inputs.Keys.ToList())
						{
							phi3.Inputs[item8] = Rewrite(phi3.Inputs[item8]);
						}
					}
				}
				result = true;
				void Count(Expr e2)
				{
					ExprUtil.Visit(e2, delegate(Expr n)
					{
						if (n is VarRef varRef && varRef.Var == phi.Dst)
						{
							mentions++;
						}
						else if (n is Load { Addr: VarRef addr } load && addr.Var == phi.Dst)
						{
							asAddress++;
							(int, bool, bool) item4 = (load.Bytes, load.Signed, load.IsFloat);
							if (!shapes.Contains(item4))
							{
								shapes.Add(item4);
							}
						}
					});
				}
				Expr Rewrite(Expr e2)
				{
					Var value;
					return ExprUtil.Map(e2, (Expr n) => (!(n is Load { Addr: VarRef addr } load) || addr.Var != phi.Dst || !replacements.TryGetValue((load.Bytes, load.Signed, load.IsFloat), out value)) ? n : new VarRef(value));
				}
			}
		}
		return result;
	}

	private static TypeRef Unref(TypeRef t)
	{
		if (t.ByRef)
		{
			return new TypeRef
			{
				Code = t.Code,
				ByRef = false,
				Pinned = t.Pinned,
				TypeDef = t.TypeDef,
				Element = t.Element,
				Args = t.Args,
				GenericParam = t.GenericParam,
				Rank = t.Rank,
				GenericDefIsValueType = t.GenericDefIsValueType
			};
		}
		return t;
	}

	private static TypeRef ThisType(LoweringContext ctx, MethodSig sig, GenericMethodInfo? g)
	{
		return new TypeRef
		{
			Code = (byte)(ctx.Model.IsGenericDef(sig.DeclaringType) ? 21 : 17),
			TypeDef = sig.DeclaringType,
			Args = (g?.ClassArgs ?? Array.Empty<TypeRef>()),
			GenericDefIsValueType = true
		};
	}

	internal static StackLocal? LocalFor(LoweringContext ctx, long offset, TypeRef type)
	{
		type = Unref(type);
		int align;
		bool known;
		int num = ctx.Model.SizeOf(type, out align, out known);
		if (num <= 0 || num > 1024)
		{
			return null;
		}
		foreach (StackLocal local in ctx.Locals)
		{
			if (local.Offset == offset && local.Size == num)
			{
				return local;
			}
			if (offset < local.Offset + local.Size && local.Offset < offset + num)
			{
				return null;
			}
		}
		CsType csType = ctx.Model.ToCs(type);
		if (!csType.IsKnown)
		{
			return null;
		}
		Var var;
		if (csType.IsFloating)
		{
			var = new Var(RegClass.Float, -5000 - Interlocked.Increment(ref _tempId), 1)
			{
				Bits = num * 8,
				Type = csType,
				Name = "local",
				IsMutable = true
			};
		}
		else
		{
			var = NewTemp(csType);
			var.Bits = ((csType.Kind == CsKind.Struct) ? 64 : Math.Min(num * 8, 64));
			var.Name = "local";
		}
		var.IsMutable = true;
		ctx.Types[var] = csType;
		StackLocal stackLocal = new StackLocal
		{
			Offset = offset,
			Size = num,
			Type = type,
			Cs = csType,
			Var = var
		};
		ctx.Locals.Add(stackLocal);
		return stackLocal;
	}

	private static StackLocal? LocalCovering(LoweringContext ctx, long offset, int bytes, out int rel)
	{
		foreach (StackLocal local in ctx.Locals)
		{
			if (offset >= local.Offset && offset + bytes <= local.Offset + local.Size)
			{
				rel = (int)(offset - local.Offset);
				return local;
			}
		}
		rel = 0;
		return null;
	}

	private static FrameArg?[] FrameArguments(LoweringContext ctx, CallExpr ce)
	{
		FrameArg?[] array = new FrameArg?[ce.Args.Count];
		GenericMethodInfo g = null;
		CallTarget target = ce.Target;
		int methodIndex;
		if (!(target is ManagedTarget managedTarget))
		{
			if (!(target is VirtualTarget virtualTarget))
			{
				return array;
			}
			methodIndex = virtualTarget.MethodIndex;
		}
		else
		{
			methodIndex = managedTarget.MethodIndex;
			g = ((managedTarget.GenericIndex >= 0) ? ctx.Env.GenericOf(managedTarget.GenericIndex) : null);
		}
		MethodSig methodSig = SigFor(ctx, methodIndex, g, (ce.Args.Count > 0) ? ce.Args[0] : null);
		int num = 0;
		if (!methodSig.IsStatic)
		{
			if (ce.Args.Count > 0 && ctx.P.Types[methodSig.DeclaringType].IsValueType)
			{
				array[0] = new FrameArg(ThisType(ctx, methodSig, g), ByValue: false, methodSig.Name == ".ctor");
			}
			num = 1;
		}
		for (int i = 0; i < methodSig.Params.Length && num + i < ce.Args.Count; i++)
		{
			ParamSig paramSig = methodSig.Params[i];
			int size;
			TypeLayout layout;
			if (paramSig.ByRef)
			{
				array[num + i] = new FrameArg(Unref(paramSig.Type), ByValue: false, paramSig.IsOut);
			}
			else if (ctx.Model.Classify(paramSig.Type, out size, out layout) == Il2CppModel.PassKind.LargeStruct)
			{
				array[num + i] = new FrameArg(paramSig.Type, ByValue: true, IsOut: false);
			}
		}
		return array;
	}

	private static CallExpr? CallOf(Stmt s)
	{
		if (s is ExprStmt exprStmt)
		{
			if (exprStmt.Value is CallExpr result)
			{
				return result;
			}
		}
		else if (s is Assign { Value: CallExpr value })
		{
			return value;
		}
		return null;
	}

	public static bool PromoteStackObjects(LoweringContext ctx)
	{
		foreach (Block block in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt2 in block.Stmts)
			{
				CallExpr callExpr = CallOf(stmt2);
				if ((object)callExpr == null)
				{
					continue;
				}
				FrameArg?[] array = FrameArguments(ctx, callExpr);
				for (int i = 0; i < array.Length; i++)
				{
					FrameArg? frameArg = array[i];
					if (frameArg.HasValue)
					{
						FrameArg valueOrDefault = frameArg.GetValueOrDefault();
						if (Simplify.Fold(callExpr.Args[i]) is StackAddr stackAddr)
						{
							LocalFor(ctx, stackAddr.Offset, valueOrDefault.Type);
						}
					}
				}
			}
		}
		if (ctx.Locals.Count == 0)
		{
			return false;
		}
		bool changed = false;
		foreach (Block block2 in ctx.Fn.Blocks)
		{
			for (int j = 0; j < block2.Stmts.Count; j++)
			{
				Stmt stmt = block2.Stmts[j];
				bool flag;
				if (stmt is StoreStmt { IsLValue: false } storeStmt && Simplify.Fold(storeStmt.Address) is StackAddr stackAddr2)
				{
					int rel;
					StackLocal stackLocal = LocalCovering(ctx, stackAddr2.Offset, storeStmt.Bytes, out rel);
					if (stackLocal != null)
					{
						storeStmt.MapExprs((Expr e) => e);
						storeStmt.Value = ExprUtil.Map(storeStmt.Value, (Expr n) => (!(n is Load)) ? n : RewriteLoad(ctx, n, ref changed));
						if (rel == 0 && storeStmt.Bytes == stackLocal.Size && (storeStmt.IsFloat == stackLocal.IsFloat || stackLocal.IsStruct))
						{
							block2.Stmts[j] = new Assign(stackLocal.Var, storeStmt.Value)
							{
								Addr = storeStmt.Addr,
								Block = block2
							};
							changed = true;
							continue;
						}
						if (!stackLocal.IsStruct)
						{
							continue;
						}
						AddressTerms addressTerms = new AddressTerms
						{
							Constant = rel
						};
						addressTerms.Terms.Add((new VarRef(stackLocal.Var), 1L));
						Expr expr = LowerAccess(ctx, addressTerms, storeStmt.Bytes, storeStmt.IsFloat, signed: false, isStore: true);
						if ((object)expr != null)
						{
							storeStmt.Address = expr;
							storeStmt.IsLValue = true;
							changed = true;
							continue;
						}
						if (SplitConstantIntoLocal(ctx, block2, j, storeStmt, stackLocal, rel))
						{
							j--;
							changed = true;
							continue;
						}
						Expr expr2 = Simplify.Fold(storeStmt.Value);
						if (expr2 is Const obj)
						{
							if (obj.Value == 0L)
							{
								goto IL_03b0;
							}
						}
						else if (expr2 is FConst fConst)
						{
							if (fConst.Value == 0.0)
							{
								goto IL_03b0;
							}
						}
						else if (expr2 is Undef)
						{
							goto IL_03b0;
						}
						flag = false;
						goto IL_03b8;
					}
				}
				bool c = false;
				stmt.MapExprs((Expr e) => ExprUtil.Map(e, (Expr n) => (!(n is Load)) ? n : RewriteLoad(ctx, n, ref c)));
				changed = changed || c;
				continue;
				IL_03b0:
				flag = true;
				goto IL_03b8;
				IL_03b8:
				if (flag)
				{
					block2.Stmts.RemoveAt(j--);
					changed = true;
				}
			}
		}
		foreach (Block block3 in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt3 in block3.Stmts)
			{
				bool c2 = false;
				stmt3.MapExprs((Expr e) => ExprUtil.Map(e, (Expr n) => (!(n is CallExpr ce)) ? n : RewriteFrameArguments(ctx, ce, ref c2)));
				changed = changed || c2;
			}
		}
		foreach (Block block4 in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt4 in block4.Stmts)
			{
				bool c3 = false;
				stmt4.MapExprs((Expr e) => ExprUtil.Map(e, (Expr n) => (!(n is CallExpr ce)) ? n : RewriteFieldAddresses(ctx, ce, ref c3)));
				changed = changed || c3;
			}
		}
		foreach (Block block5 in ctx.Fn.Blocks)
		{
			for (int num = 0; num < block5.Stmts.Count; num++)
			{
				if (!(block5.Stmts[num] is ExprStmt { Value: CallExpr { Target: ManagedTarget target } value }))
				{
					continue;
				}
				List<Expr> args = value.Args;
				if (args != null && args.Count >= 1 && args[0] is AddrOf { Inner: VarRef inner })
				{
					Var v = inner.Var;
					StackLocal stackLocal2 = ctx.Locals.FirstOrDefault((StackLocal l) => l.Var == v);
					if (stackLocal2 != null && stackLocal2.IsStruct && !(ctx.P.Methods[target.MethodIndex].Name != ".ctor"))
					{
						block5.Stmts[num] = new Assign(v, new NewValue(stackLocal2.Cs, target.MethodIndex, target.GenericIndex, value.Args.Skip(1).ToList()))
						{
							Addr = block5.Stmts[num].Addr,
							Block = block5
						};
						changed = true;
					}
				}
			}
		}
		return changed;
	}

	private static Expr RewriteLoad(LoweringContext ctx, Expr n, ref bool changed)
	{
		if (n is Load load && Simplify.Fold(load.Addr) is StackAddr stackAddr)
		{
			int rel;
			StackLocal stackLocal = LocalCovering(ctx, stackAddr.Offset, load.Bytes, out rel);
			if (stackLocal != null)
			{
				if (rel == 0 && load.Bytes == stackLocal.Size && (load.IsFloat == stackLocal.IsFloat || stackLocal.IsStruct))
				{
					changed = true;
					Expr expr = new VarRef(stackLocal.Var);
					if (load.IsFloat || load.Bytes >= 8 || !load.Signed)
					{
						return expr;
					}
					return new Ext(Signed: true, load.Bytes * 8, expr);
				}
				if (!stackLocal.IsStruct)
				{
					return n;
				}
				AddressTerms addressTerms = new AddressTerms
				{
					Constant = rel
				};
				addressTerms.Terms.Add((new VarRef(stackLocal.Var), 1L));
				Expr expr2 = LowerAccess(ctx, addressTerms, load.Bytes, load.IsFloat, load.Signed, isStore: false);
				if ((object)expr2 == null)
				{
					return n;
				}
				changed = true;
				return expr2;
			}
		}
		return n;
	}

	private static Expr RewriteFieldAddresses(LoweringContext ctx, CallExpr ce, ref bool changed)
	{
		FrameArg?[] array = FrameArguments(ctx, ce);
		List<Expr> list = null;
		FrameArg valueOrDefault = default(FrameArg);
		for (int i = 0; i < array.Length; i++)
		{
			FrameArg? frameArg = array[i];
			int num;
			if (frameArg.HasValue)
			{
				valueOrDefault = frameArg.GetValueOrDefault();
				num = ((!valueOrDefault.ByValue) ? 1 : 0);
			}
			else
			{
				num = 0;
			}
			bool flag = num == 0;
			if (!flag)
			{
				Expr expr = ce.Args[i];
				bool flag2 = ((expr is AddrOf || expr is StackAddr || expr is Const) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				continue;
			}
			AddressTerms addressTerms = Decompose(ce.Args[i]);
			if (addressTerms.Terms.Count != 1 || addressTerms.Terms[0].Coeff != 1 || addressTerms.Constant <= 0 || !IsObjectLike(TypeOf(ctx, addressTerms.Terms[0].Expr)))
			{
				continue;
			}
			TypeRef typeRef = TypeOf(ctx, addressTerms.Terms[0].Expr).Ref;
			flag = typeRef == null || typeRef.TypeDef < 0;
			if (!flag)
			{
				byte code = typeRef.Code;
				bool flag2 = (((uint)(code - 17) <= 1u || code == 21) ? true : false);
				flag = !flag2;
			}
			if (flag)
			{
				continue;
			}
			int align;
			int num2 = ctx.Model.SizeOf(Unref(valueOrDefault.Type), out align, out flag);
			if (num2 <= 0 || !(LowerAccess(ctx, addressTerms, num2, isFloat: false, signed: false, isStore: false, allowPack: false) is FieldAccess fieldAccess))
			{
				continue;
			}
			TypeRef typeRef2 = TypeOf(ctx, fieldAccess).Ref;
			if (typeRef2 != null && typeRef2.TypeDef == Unref(valueOrDefault.Type).TypeDef)
			{
				if (list == null)
				{
					list = ce.Args.ToList();
				}
				list[i] = new AddrOf(fieldAccess);
			}
		}
		if (list == null)
		{
			return ce;
		}
		changed = true;
		return ce with
		{
			Args = list
		};
	}

	private static Expr RewriteFrameArguments(LoweringContext ctx, CallExpr ce, ref bool changed)
	{
		FrameArg?[] array = FrameArguments(ctx, ce);
		List<Expr> list = null;
		for (int i = 0; i < array.Length; i++)
		{
			FrameArg? frameArg = array[i];
			if (!frameArg.HasValue)
			{
				continue;
			}
			FrameArg valueOrDefault = frameArg.GetValueOrDefault();
			Expr expr = Simplify.Fold(ce.Args[i]);
			StackAddr sa = expr as StackAddr;
			if ((object)sa == null)
			{
				continue;
			}
			StackLocal stackLocal = ctx.Locals.FirstOrDefault((StackLocal l) => l.Offset == sa.Offset);
			if (stackLocal != null && stackLocal.Size == ctx.Model.SizeOf(Unref(valueOrDefault.Type), out var _, out var _))
			{
				if (list == null)
				{
					list = ce.Args.ToList();
				}
				list[i] = (valueOrDefault.ByValue ? ((Expr)new VarRef(stackLocal.Var)) : ((Expr)new AddrOf(new VarRef(stackLocal.Var))));
			}
		}
		if (list == null)
		{
			return ce;
		}
		changed = true;
		return ce with
		{
			Args = list
		};
	}

	private static bool SplitConstantIntoLocal(LoweringContext ctx, Block b, int index, StoreStmt st, StackLocal local, int rel)
	{
		Expr expr = Simplify.Fold(st.Value);
		ulong bits;
		if (!(expr is Const obj))
		{
			if (!(expr is FConst fConst) || !st.IsFloat)
			{
				return false;
			}
			bits = (ulong)(fConst.IsDouble ? BitConverter.DoubleToInt64Bits(fConst.Value) : ((uint)BitConverter.SingleToInt32Bits((float)fConst.Value)));
		}
		else
		{
			bits = (ulong)obj.Value;
		}
		int bytes = st.Bytes;
		if ((bytes < 2 || bytes > 8) ? true : false)
		{
			return false;
		}
		TypeLayout layout = ctx.Model.Layout(local.Type);
		List<Stmt> list = SplitConstant(st, bits, layout, rel, (FieldSlot f) => new StackAddr(local.Offset + f.Offset), b);
		if (list == null)
		{
			return false;
		}
		b.Stmts.RemoveAt(index);
		b.Stmts.InsertRange(index, list);
		return true;
	}

	private static VarRef? RootVar(Expr e)
	{
		while (e is FieldAccess fieldAccess)
		{
			e = fieldAccess.Object;
		}
		return e as VarRef;
	}

	public static void RemoveDeadLocalStores(LoweringContext ctx)
	{
		if (ctx.Locals.Count == 0)
		{
			return;
		}
		IrFunction fn = ctx.Fn;
		foreach (StackLocal local in ctx.Locals)
		{
			Var v = local.Var;
			if (fn.Entry.Stmts.Count > 0)
			{
				Block entry = fn.Entry;
				int num = 0;
				while (num < entry.Stmts.Count)
				{
					Stmt stmt = entry.Stmts[num];
					StoreStmt storeStmt = stmt as StoreStmt;
					bool flag = storeStmt != null && storeStmt.IsLValue && RootVar(storeStmt.Address)?.Var == v;
					bool flag2;
					if (flag)
					{
						Expr expr = Simplify.Fold(storeStmt.Value);
						if (expr is Const obj)
						{
							if (obj.Value == 0L)
							{
								goto IL_0141;
							}
						}
						else if (expr is FConst fConst)
						{
							if (fConst.Value == 0.0)
							{
								goto IL_0141;
							}
						}
						else if (expr is Undef)
						{
							goto IL_0141;
						}
						flag2 = false;
						goto IL_0149;
					}
					goto IL_014d;
					IL_0149:
					flag = flag2;
					goto IL_014d;
					IL_014d:
					if (flag)
					{
						entry.Stmts.RemoveAt(num--);
					}
					else
					{
						bool mentions = false;
						foreach (Expr item4 in stmt.Operands())
						{
							ExprUtil.Visit(item4, delegate(Expr n)
							{
								if (n is VarRef varRef && varRef.Var == v)
								{
									mentions = true;
								}
							});
						}
						if (mentions || stmt is Terminator)
						{
							break;
						}
					}
					num++;
					continue;
					IL_0141:
					flag2 = true;
					goto IL_0149;
				}
			}
			Dictionary<Block, bool> liveOut = fn.Blocks.ToDictionary((Block b) => b, (Block _) => false);
			bool flag3 = true;
			int num2 = 0;
			while (flag3 && num2 < 50)
			{
				flag3 = false;
				foreach (Block item5 in fn.Blocks.AsEnumerable().Reverse())
				{
					bool flag4 = Cfg.SuccessorsOf(item5).Any((Block sc) => LiveIn(sc));
					if (flag4 != liveOut[item5])
					{
						liveOut[item5] = flag4;
						flag3 = true;
					}
				}
				num2++;
			}
			foreach (Block block in fn.Blocks)
			{
				bool flag5 = liveOut[block];
				for (int num3 = block.Stmts.Count - 1; num3 >= 0; num3--)
				{
					Stmt stmt2 = block.Stmts[num3];
					bool item = Effect(stmt2).Partial;
					if (!flag5 && (item || (stmt2 is Assign assign && !(assign.Value is CallExpr) && assign.Dst == v) || (stmt2 is StoreStmt { IsLValue: not false, Address: VarRef address } && address.Var == v)) && (!(stmt2 is StoreStmt storeStmt3) || !ExprUtil.HasCall(storeStmt3.Value)) && (!(stmt2 is Assign assign2) || !ExprUtil.HasCall(assign2.Value)))
					{
						block.Stmts.RemoveAt(num3);
					}
					else
					{
						flag5 = Step(stmt2, flag5);
					}
				}
			}
			(bool Uses, bool Kills, bool Partial) Effect(Stmt s)
			{
				if (!(s is Assign assign3))
				{
					if (s is StoreStmt { IsLValue: not false } storeStmt4)
					{
						if (storeStmt4.Address is VarRef varRef && varRef.Var == v)
						{
							return (Uses: Mentions(storeStmt4.Value), Kills: true, Partial: false);
						}
						StoreStmt storeStmt5 = storeStmt4;
						if (RootVar(storeStmt5.Address)?.Var == v)
						{
							return (Uses: Mentions(storeStmt5.Value) || (storeStmt5.Address is FieldAccess fieldAccess && !(fieldAccess.Object is VarRef) && Mentions(fieldAccess.Object)), Kills: false, Partial: true);
						}
					}
				}
				else if (assign3.Dst == v)
				{
					return (Uses: Mentions(assign3.Value), Kills: true, Partial: false);
				}
				CallExpr callExpr = CallOf(s);
				if ((object)callExpr != null)
				{
					FrameArg?[] array = FrameArguments(ctx, callExpr);
					bool item2 = false;
					bool item3 = false;
					for (int i = 0; i < callExpr.Args.Count; i++)
					{
						if (callExpr.Args[i] is AddrOf { Inner: VarRef inner } && inner.Var == v)
						{
							FrameArg? frameArg = array[i];
							if (frameArg.HasValue && frameArg.GetValueOrDefault().IsOut)
							{
								item2 = true;
								continue;
							}
						}
						if (Mentions(callExpr.Args[i]))
						{
							item3 = true;
						}
					}
					if (callExpr.Target is IndirectTarget indirectTarget && Mentions(indirectTarget.Address))
					{
						item3 = true;
					}
					return (Uses: item3, Kills: item2, Partial: false);
				}
				foreach (Expr item6 in s.Operands())
				{
					if (Mentions(item6))
					{
						return (Uses: true, Kills: false, Partial: false);
					}
				}
				return (Uses: false, Kills: false, Partial: false);
			}
			bool LiveIn(Block b)
			{
				bool flag6 = liveOut[b];
				for (int num4 = b.Stmts.Count - 1; num4 >= 0; num4--)
				{
					flag6 = Step(b.Stmts[num4], flag6);
				}
				foreach (PhiNode phi in b.Phis)
				{
					foreach (Expr value in phi.Inputs.Values)
					{
						if (Mentions(value))
						{
							flag6 = true;
						}
					}
				}
				return flag6;
			}
			bool Mentions(Expr e)
			{
				bool f = false;
				ExprUtil.Visit(e, delegate(Expr n)
				{
					if (n is VarRef varRef && varRef.Var == v)
					{
						f = true;
					}
				});
				return f;
			}
			bool Step(Stmt s, bool liveAfter)
			{
				(bool Uses, bool Kills, bool Partial) tuple = Effect(s);
				var (flag6, flag7, _) = tuple;
				if (tuple.Partial)
				{
					return liveAfter || flag6;
				}
				if (!flag6)
				{
					if (liveAfter)
					{
						return !flag7;
					}
					return false;
				}
				return true;
			}
		}
	}

	private static void NarrowFrameConstants(IrFunction fn)
	{
		HashSet<long> narrow = new HashSet<long>();
		foreach (Block block in fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				StoreStmt storeStmt = stmt as StoreStmt;
				bool flag;
				if (storeStmt != null && !storeStmt.IsLValue)
				{
					int bytes = storeStmt.Bytes;
					if ((uint)(bytes - 1) <= 1u || bytes == 4)
					{
						flag = true;
						goto IL_006e;
					}
				}
				flag = false;
				goto IL_006e;
				IL_006e:
				if (flag && Simplify.Fold(storeStmt.Address) is StackAddr stackAddr)
				{
					narrow.Add(stackAddr.Offset & -8);
				}
				foreach (Expr item in stmt.Operands())
				{
					Scan(item);
				}
			}
		}
		if (narrow.Count == 0)
		{
			return;
		}
		foreach (Block block2 in fn.Blocks)
		{
			for (int i = 0; i < block2.Stmts.Count; i++)
			{
				if (!(block2.Stmts[i] is StoreStmt { IsLValue: false, Bytes: 8 } storeStmt2) || !(Simplify.Fold(storeStmt2.Address) is StackAddr stackAddr2) || !narrow.Contains(stackAddr2.Offset & -8))
				{
					continue;
				}
				Expr expr = Simplify.Fold(storeStmt2.Value);
				Expr value;
				Expr value2;
				if (expr is Const obj)
				{
					if (obj.Value == 0L)
					{
						value = (value2 = new Const(0L, 32));
					}
					else
					{
						value = new Const((int)obj.Value, 32);
						value2 = new Const((int)(obj.Value >> 32), 32);
					}
				}
				else if (!(expr is Undef))
				{
					if (!(expr is FConst { Value: 0.0 }))
					{
						continue;
					}
					value = (value2 = new FConst(0.0, IsDouble: false));
				}
				else
				{
					value = (value2 = new Undef());
				}
				bool isFloat = storeStmt2.IsFloat || expr is FConst;
				StoreStmt storeStmt3 = new StoreStmt(new StackAddr(stackAddr2.Offset), value, 4, isFloat)
				{
					Addr = storeStmt2.Addr,
					Block = block2
				};
				StoreStmt storeStmt4 = new StoreStmt(new StackAddr(stackAddr2.Offset + 4), value2, 4, isFloat)
				{
					Addr = storeStmt2.Addr,
					Block = block2
				};
				block2.Stmts.RemoveAt(i);
				block2.Stmts.InsertRange(i, new Stmt[2] { storeStmt3, storeStmt4 });
				i++;
			}
		}
		void Scan(Expr e)
		{
			Load load = e as Load;
			bool flag2;
			if ((object)load != null)
			{
				int bytes2 = load.Bytes;
				if ((uint)(bytes2 - 1) <= 1u || bytes2 == 4)
				{
					flag2 = true;
					goto IL_0021;
				}
			}
			flag2 = false;
			goto IL_0021;
			IL_0021:
			if (flag2 && Simplify.Fold(load.Addr) is StackAddr stackAddr3)
			{
				narrow.Add(stackAddr3.Offset & -8);
				return;
			}
			foreach (Expr item2 in ExprUtil.Children(e))
			{
				Scan(item2);
			}
		}
	}

	public static bool DemoteStackSlots(LoweringContext ctx, bool substituteOnly = false)
	{
		IrFunction fn = ctx.Fn;
		bool flag = false;
		if (!substituteOnly)
		{
			NarrowFrameConstants(fn);
		}
		Dictionary<long, FrameSlot> slots = new Dictionary<long, FrameSlot>();
		List<long> escapes = new List<long>();
		List<(long, StoreStmt, Block, int)> list = new List<(long, StoreStmt, Block, int)>();
		HashSet<(long Off, int Bytes)> ranges = new HashSet<(long, int)>();
		Block curB = null;
		int curI = 0;
		Expr value;
		foreach (Block block2 in fn.Blocks)
		{
			for (int i = 0; i < block2.Stmts.Count; i++)
			{
				Stmt stmt = block2.Stmts[i];
				curB = block2;
				curI = i;
				bool flag2;
				if (stmt is StoreStmt { IsLValue: false } storeStmt && Simplify.Fold(storeStmt.Address) is StackAddr stackAddr)
				{
					value = Simplify.Fold(storeStmt.Value);
					if (value is Const obj)
					{
						if (obj.Value == 0L)
						{
							goto IL_0116;
						}
					}
					else if (value is FConst fConst)
					{
						if (fConst.Value == 0.0)
						{
							goto IL_0116;
						}
					}
					else if (value is Undef)
					{
						goto IL_0116;
					}
					flag2 = false;
					goto IL_011e;
				}
				foreach (Expr item3 in stmt.Operands())
				{
					Walk(item3);
				}
				continue;
				IL_011e:
				if (flag2)
				{
					list.Add((stackAddr.Offset, storeStmt, block2, i));
				}
				else
				{
					Access(stackAddr.Offset, storeStmt.Bytes, storeStmt.IsFloat, isRead: false).Stores.Add((block2, i, storeStmt));
				}
				Walk(storeStmt.Value);
				continue;
				IL_0116:
				flag2 = true;
				goto IL_011e;
			}
		}
		foreach (Block block3 in fn.Blocks)
		{
			foreach (PhiNode phi in block3.Phis)
			{
				foreach (KeyValuePair<Block, Expr> input in phi.Inputs)
				{
					input.Deconstruct(out var key, out value);
					Block block = key;
					Expr e = value;
					curB = block;
					curI = int.MaxValue;
					Walk(e);
				}
			}
		}
		foreach (var (num, storeStmt2, item, item2) in list)
		{
			ranges.Add((num, storeStmt2.Bytes));
			if (!slots.TryGetValue(num, out FrameSlot value2))
			{
				Dictionary<long, FrameSlot> dictionary = slots;
				FrameSlot obj2 = new FrameSlot
				{
					Offset = num,
					Bytes = storeStmt2.Bytes,
					IsFloat = storeStmt2.IsFloat
				};
				value2 = obj2;
				dictionary[num] = obj2;
			}
			else if (value2.Bytes != storeStmt2.Bytes)
			{
				value2.Conflict = true;
			}
			value2.Stores.Add((item, item2, storeStmt2));
		}
		if (slots.Count == 0)
		{
			return false;
		}
		List<FrameSlot> list2 = slots.Values.OrderBy((FrameSlot x) => x.Offset).ToList();
		for (int num2 = 0; num2 < list2.Count; num2++)
		{
			for (int num3 = num2 + 1; num3 < list2.Count && list2[num3].Offset < list2[num2].Offset + list2[num2].Bytes; num3++)
			{
				list2[num2].Conflict = (list2[num3].Conflict = true);
			}
		}
		foreach (FrameSlot item4 in list2)
		{
			foreach (var (num4, num5) in ranges)
			{
				if (num4 < item4.Offset + item4.Bytes && item4.Offset < num4 + num5 && (num4 != item4.Offset || num5 != item4.Bytes))
				{
					item4.Conflict = true;
				}
			}
			foreach (long item5 in escapes)
			{
				if (item4.Offset + item4.Bytes > item5 && item4.Offset < item5 + 128)
				{
					item4.Conflict = true;
				}
			}
			foreach (StackLocal local in ctx.Locals)
			{
				if (item4.Offset < local.Offset + local.Size && local.Offset < item4.Offset + item4.Bytes)
				{
					item4.Conflict = true;
				}
			}
			int bytes = item4.Bytes;
			if (((uint)(bytes - 1) > 1u && bytes != 4 && bytes != 8) || 1 == 0)
			{
				item4.Conflict = true;
			}
		}
		Cfg cfg = new Cfg(fn);
		foreach (FrameSlot item6 in list2)
		{
			if (item6.Conflict || item6.Stores.Count != 1 || item6.Reads == 0)
			{
				continue;
			}
			var (sb, sidx, storeStmt3) = item6.Stores[0];
			if (!Optimizer.IsTrivial(storeStmt3.Value) || storeStmt3.Value is Undef)
			{
				continue;
			}
			bool mutableRef = false;
			ExprUtil.Visit(storeStmt3.Value, delegate(Expr n)
			{
				if (n is VarRef varRef && varRef.Var.IsMutable)
				{
					mutableRef = true;
				}
			});
			if (!mutableRef && !item6.Loads.Any<(Block, int)>(((Block B, int Index) l) => !((l.B == sb) ? (l.Index > sidx) : cfg.Dominates(sb, l.B))))
			{
				Expr expr = storeStmt3.Value;
				if (!item6.IsFloat && item6.Bytes < 8)
				{
					expr = new Trunc(expr, item6.Bytes * 8);
				}
				item6.Subst = expr;
				flag = true;
			}
		}
		if (substituteOnly && !flag)
		{
			return false;
		}
		foreach (FrameSlot item7 in list2)
		{
			if (!substituteOnly && !item7.Conflict && item7.Reads != 0 && (object)item7.Subst == null)
			{
				int num6 = Interlocked.Increment(ref _tempId);
				item7.Var = (item7.IsFloat ? new Var(RegClass.Float, -7000 - num6, 1)
				{
					Bits = item7.Bytes * 8
				} : new Var(RegClass.Int, -7000 - num6, 1)
				{
					Bits = Math.Min(item7.Bytes * 8, 64)
				});
				if (item7.IsFloat)
				{
					item7.Var.Type = ((item7.Bytes == 8) ? CsType.Double : CsType.Single);
				}
				item7.Var.IsMutable = true;
			}
		}
		foreach (Block block4 in fn.Blocks)
		{
			for (int num7 = 0; num7 < block4.Stmts.Count; num7++)
			{
				Stmt stmt2 = block4.Stmts[num7];
				if (stmt2 is StoreStmt { IsLValue: false } storeStmt4 && Simplify.Fold(storeStmt4.Address) is StackAddr stackAddr2 && slots.TryGetValue(stackAddr2.Offset, out FrameSlot value3) && !value3.Conflict && value3.Bytes == storeStmt4.Bytes)
				{
					if ((object)value3.Subst != null)
					{
						block4.Stmts.RemoveAt(num7--);
					}
					else
					{
						if (value3.Var == null && substituteOnly)
						{
							continue;
						}
						if (value3.Var == null)
						{
							if (!ExprUtil.HasCall(storeStmt4.Value))
							{
								block4.Stmts.RemoveAt(num7--);
							}
							continue;
						}
						Expr expr2 = Rewrite(storeStmt4.Value);
						if (!value3.IsFloat && value3.Bytes < 8)
						{
							expr2 = new Trunc(expr2, value3.Bytes * 8);
						}
						block4.Stmts[num7] = new Assign(value3.Var, expr2)
						{
							Addr = storeStmt4.Addr,
							Block = block4
						};
					}
				}
				else
				{
					stmt2.MapExprs(Rewrite);
				}
			}
			foreach (PhiNode phi2 in block4.Phis)
			{
				foreach (Block item8 in phi2.Inputs.Keys.ToList())
				{
					phi2.Inputs[item8] = Rewrite(phi2.Inputs[item8]);
				}
			}
		}
		return flag;
		FrameSlot Access(long off, int num8, bool isFloat, bool isRead)
		{
			ranges.Add((off, num8));
			if (!slots.TryGetValue(off, out FrameSlot value4))
			{
				Dictionary<long, FrameSlot> dictionary2 = slots;
				FrameSlot obj3 = new FrameSlot
				{
					Offset = off,
					Bytes = num8,
					IsFloat = isFloat
				};
				value4 = obj3;
				dictionary2[off] = obj3;
			}
			else if (value4.Bytes != num8 || value4.IsFloat != isFloat)
			{
				value4.Conflict = true;
			}
			if (isRead)
			{
				value4.Reads++;
				value4.Loads.Add((curB, curI));
			}
			return value4;
		}
		Expr Rewrite(Expr e2)
		{
			return ExprUtil.Map(e2, delegate(Expr n)
			{
				if (n is Load load && Simplify.Fold(load.Addr) is StackAddr stackAddr3 && slots.TryGetValue(stackAddr3.Offset, out FrameSlot value4))
				{
					Expr subst = value4.Subst;
					if ((object)subst != null && value4.Bytes == load.Bytes && value4.IsFloat == load.IsFloat)
					{
						if (!load.IsFloat && load.Bytes != 8)
						{
							return new Ext(load.Signed, load.Bytes * 8, subst);
						}
						return subst;
					}
				}
				if (n is Load load2 && Simplify.Fold(load2.Addr) is StackAddr stackAddr4 && slots.TryGetValue(stackAddr4.Offset, out FrameSlot value5) && value5.Var != null && value5.Bytes == load2.Bytes && value5.IsFloat == load2.IsFloat)
				{
					Expr expr3 = new VarRef(value5.Var);
					if (!load2.IsFloat && load2.Bytes != 8)
					{
						return new Ext(load2.Signed, load2.Bytes * 8, expr3);
					}
					return expr3;
				}
				return n;
			});
		}
		void Walk(Expr expr3)
		{
			if (expr3 is Load load && Simplify.Fold(load.Addr) is StackAddr stackAddr3)
			{
				Access(stackAddr3.Offset, load.Bytes, load.IsFloat, isRead: true);
			}
			else
			{
				if (!(expr3 is StackAddr stackAddr4))
				{
					foreach (Expr item9 in ExprUtil.Children(expr3))
					{
						Walk(item9);
					}
					return;
				}
				escapes.Add(stackAddr4.Offset);
			}
		}
	}

	private static Expr SeeAddress(Expr e, int depth = 5)
	{
		if (depth <= 0)
		{
			return e;
		}
		return ExprUtil.Map(e, delegate(Expr n)
		{
			if (n is VarRef varRef)
			{
				Var var = varRef.Var;
				if (var != null && var.Def is Assign assign)
				{
					Expr value = assign.Value;
					if (IsAddressArithmetic(value))
					{
						return SeeAddress(value, depth - 1);
					}
				}
			}
			return n;
		});
	}

	private static bool IsAddressArithmetic(Expr e)
	{
		if (!(e is Const) && !(e is StackAddr) && !(e is VarRef) && !(e is ClassOf) && !(e is StaticBase))
		{
			if (e is Bin { Op: var op } bin)
			{
				if (op <= BinOp.Mul || op == BinOp.Shl)
				{
					return IsAddressArithmetic(bin.A) && IsAddressArithmetic(bin.B);
				}
			}
			else
			{
				if (e is Ext ext)
				{
					return IsAddressArithmetic(ext.A);
				}
				if (e is Trunc trunc)
				{
					return IsAddressArithmetic(trunc.A);
				}
			}
			return false;
		}
		return true;
	}

	private static AddressTerms Decompose(Expr addr)
	{
		addr = SeeAddress(addr);
		AddressTerms t = new AddressTerms();
		Walk(addr, 1L);
		return t;
		void Walk(Expr e, long mult)
		{
			if (!(e is Const obj))
			{
				if (e is Bin { Op: var op } bin)
				{
					switch (op)
					{
					case BinOp.Shl:
						if (bin.B is Const obj4)
						{
							Bin bin4 = bin;
							if (bin4.Width == 64)
							{
								long value = obj4.Value;
								if (value >= 0 && value < 16)
								{
									Walk(bin4.A, mult << (int)obj4.Value);
									return;
								}
							}
						}
						break;
					case BinOp.Mul:
						if (bin.B is Const obj2)
						{
							Const obj3 = obj2;
							Bin bin3 = bin;
							if (bin3.Width == 64)
							{
								Walk(bin3.A, mult * obj3.Value);
								return;
							}
						}
						break;
					case BinOp.Add:
						if (bin.Width == 64)
						{
							Walk(bin.A, mult);
							Walk(bin.B, mult);
							return;
						}
						break;
					case BinOp.Sub:
					{
						Bin bin2 = bin;
						if (bin2.Width == 64)
						{
							Walk(bin2.A, mult);
							Walk(bin2.B, -mult);
							return;
						}
						break;
					}
					}
				}
				t.Terms.Add((e, mult));
			}
			else
			{
				t.Constant += obj.Value * mult;
			}
		}
	}

	private static bool IsObjectLike(CsType t)
	{
		CsKind kind = t.Kind;
		if (kind - 6 <= CsKind.Bool)
		{
			return t.Ref != null;
		}
		return false;
	}

	public static bool LowerMemory(LoweringContext ctx)
	{
		bool changed = false;
		foreach (Block block in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				if (stmt is StoreStmt { IsLValue: false } storeStmt)
				{
					storeStmt.MapExprs((Expr e) => e);
					if (LowerStoreTarget(ctx, storeStmt))
					{
						changed = true;
					}
				}
				stmt.MapExprs((Expr e) => ExprUtil.Map(e, delegate(Expr n)
				{
					if (n is Load l)
					{
						Expr expr = LowerLoad(ctx, l);
						if ((object)expr != null)
						{
							changed = true;
							return expr;
						}
					}
					return n;
				}));
			}
		}
		return changed;
	}

	private static Expr? ArrayEmptyCall(LoweringContext ctx, Load l)
	{
		int num = 0;
		Expr expr = l;
		while (expr is Load { Bytes: 8 } load)
		{
			expr = ((load.Addr is Bin { Op: BinOp.Add } bin && bin.B is Const) ? bin.A : load.Addr);
			num++;
		}
		if (num != 4 || !(expr is MethodSpecOf methodSpecOf))
		{
			return null;
		}
		GenericMethodInfo genericMethodInfo = ctx.Env.GenericOf(methodSpecOf.SpecIndex);
		if (genericMethodInfo == null)
		{
			return null;
		}
		MethodInfo methodInfo = ctx.P.Methods[genericMethodInfo.MethodDefIndex];
		if (methodInfo.Name != "Empty" || ctx.P.Types[methodInfo.TypeIndex].Name != "Array")
		{
			return null;
		}
		return new CallExpr(new ManagedTarget(genericMethodInfo.MethodDefIndex, methodSpecOf.SpecIndex), new List<Expr>());
	}

	private static Expr? LowerLoad(LoweringContext ctx, Load l)
	{
		Expr expr = ArrayEmptyCall(ctx, l);
		if ((object)expr != null)
		{
			return expr;
		}
		if (l.Addr is BoxedData boxedData)
		{
			return new UnboxValue(boxedData.Obj, l.Bytes, l.Signed, l.IsFloat);
		}
		AddressTerms d = Decompose(l.Addr);
		return LowerAccess(ctx, d, l.Bytes, l.IsFloat, l.Signed, isStore: false);
	}

	private static bool LowerStoreTarget(LoweringContext ctx, StoreStmt st)
	{
		AddressTerms d = Decompose(st.Address);
		Expr expr = LowerAccess(ctx, d, st.Bytes, st.IsFloat, signed: false, isStore: true);
		if ((object)expr == null)
		{
			return false;
		}
		st.Address = expr;
		st.IsLValue = true;
		return true;
	}

	private static Expr? LowerAccess(LoweringContext ctx, AddressTerms d, int bytes, bool isFloat, bool signed, bool isStore, bool allowPack = true)
	{
		Expr expr = LowerAccessCore(ctx, d, bytes, isFloat, signed, isStore);
		bool flag = !allowPack || isStore;
		if (!flag)
		{
			bool flag2 = ((bytes == 8 || bytes == 16) ? true : false);
			flag = !flag2;
		}
		if (flag || (!isFloat && bytes != 8))
		{
			return expr;
		}
		if ((object)expr != null)
		{
			CsType csType = TypeOf(ctx, expr);
			bool num;
			if (!isFloat)
			{
				num = csType.Kind != CsKind.Struct;
			}
			else
			{
				if (bytes != 8)
				{
					goto IL_006d;
				}
				num = csType.Kind == CsKind.Double;
			}
			if (num)
			{
				return expr;
			}
		}
		goto IL_006d;
		IL_006d:
		List<Expr> list = new List<Expr>();
		for (int i = 0; i < bytes / 4; i++)
		{
			AddressTerms addressTerms = new AddressTerms
			{
				Constant = d.Constant + 4 * i
			};
			addressTerms.Terms.AddRange(d.Terms);
			Expr expr2 = LowerAccess(ctx, addressTerms, 4, isFloat: true, signed: false, isStore: false, allowPack: false);
			if ((object)expr2 == null || TypeOf(ctx, expr2).Kind != CsKind.Float)
			{
				return expr;
			}
			list.Add(expr2);
		}
		return new Pack(list);
	}

	private static Expr? LowerAccessCore(LoweringContext ctx, AddressTerms d, int bytes, bool isFloat, bool signed, bool isStore)
	{
		DecompilerEnvironment env = ctx.Env;
		(Expr, long)? tuple = null;
		foreach (var term in d.Terms)
		{
			bool flag = term.Coeff == 1;
			if (flag)
			{
				bool flag2 = IsObjectLike(TypeOf(ctx, term.Expr));
				if (!flag2)
				{
					Expr item = term.Expr;
					bool flag3 = ((item is ClassOf || item is StaticBase) ? true : false);
					flag2 = flag3;
				}
				flag = flag2;
			}
			if (flag)
			{
				tuple = term;
				break;
			}
		}
		if (!tuple.HasValue)
		{
			return null;
		}
		Expr baseExpr = tuple.Value.Item1;
		List<(Expr, long)> list = d.Terms.Where<(Expr, long)>(((Expr Expr, long Coeff) t) => (object)t.Expr != baseExpr).ToList();
		if (baseExpr is ClassOf classOf)
		{
			if (!isStore && list.Count == 0 && d.Constant == env.Class.StaticFields && bytes == 8)
			{
				return new StaticBase(classOf.TypeIndex);
			}
			return null;
		}
		if (baseExpr is StaticBase staticBase)
		{
			if (list.Count != 0)
			{
				return null;
			}
			TypeRef typeRef = ctx.P.TypeTable.Get(staticBase.TypeIndex);
			if (typeRef.TypeDef < 0)
			{
				return null;
			}
			TypeLayout typeLayout = ctx.Model.Layout(typeRef);
			FieldSlot fieldSlot = typeLayout.StaticAt((int)d.Constant);
			bool flag4 = fieldSlot != null && fieldSlot.Type.IsValueType && (fieldSlot.Type.TypeDef < 0 || !ctx.P.Types[fieldSlot.Type.TypeDef].IsEnum);
			if (fieldSlot != null && (bytes == fieldSlot.Size || fieldSlot.Size == 0 || (bytes < fieldSlot.Size && !flag4)))
			{
				return new StaticFieldAccess(fieldSlot.FieldIndex, bytes);
			}
			FieldSlot fieldSlot2 = typeLayout.StaticCovering((int)d.Constant);
			if (fieldSlot2 == null || fieldSlot2.Type.TypeDef < 0 || !fieldSlot2.Type.IsValueType)
			{
				return null;
			}
			List<FieldSlot> list2 = FieldPath(ctx, ctx.Model.Layout(fieldSlot2.Type), (int)d.Constant - fieldSlot2.Offset, bytes, new List<FieldSlot>());
			if (list2 == null)
			{
				return null;
			}
			Expr expr = new StaticFieldAccess(fieldSlot2.FieldIndex, fieldSlot2.Size);
			for (int num = 0; num < list2.Count; num++)
			{
				expr = new FieldAccess(expr, list2[num].FieldIndex, (num == list2.Count - 1) ? bytes : list2[num].Size);
			}
			return expr;
		}
		TypeRef typeRef2 = TypeOf(ctx, baseExpr).Ref;
		if (typeRef2 == null)
		{
			return null;
		}
		byte code = typeRef2.Code;
		if ((code == 20 || code == 29) ? true : false)
		{
			TypeRef element = typeRef2.Element;
			if (element != null)
			{
				bool flag = list.Count == 0 && d.Constant == 24;
				if (flag)
				{
					bool flag2 = ((bytes == 4 || bytes == 8) ? true : false);
					flag = flag2;
				}
				if (flag && !isStore)
				{
					return new ArrayLength(baseExpr);
				}
				int align;
				bool known;
				int num2 = ctx.Model.SizeOf(element, out align, out known);
				if (!known || num2 <= 0 || d.Constant < 32)
				{
					return null;
				}
				long num3 = d.Constant - 32;
				if (list.Count == 0)
				{
					if (num3 % num2 != 0L)
					{
						return null;
					}
					return new ArrayElem(baseExpr, new Const(num3 / num2), bytes, isFloat);
				}
				if (list.Count == 1 && list[0].Item2 == num2 && num3 % num2 == 0L)
				{
					Expr expr2 = StripIndex(list[0].Item1);
					if (num3 != 0L)
					{
						expr2 = new Bin(BinOp.Add, expr2, new Const(num3 / num2));
					}
					return new ArrayElem(baseExpr, expr2, bytes, isFloat);
				}
				return null;
			}
		}
		if (typeRef2.Code == 14)
		{
			if (list.Count == 0 && d.Constant == 16 && bytes == 4 && !isStore)
			{
				return new StringLength(baseExpr);
			}
			if (bytes == 2 && !isStore && d.Constant >= 20)
			{
				long num4 = d.Constant - 20;
				if (list.Count == 0 && num4 % 2 == 0L)
				{
					return new StringChar(baseExpr, new Const(num4 / 2));
				}
				if (list.Count == 1 && list[0].Item2 == 2 && num4 % 2 == 0L)
				{
					Expr expr3 = StripIndex(list[0].Item1);
					if (num4 != 0L)
					{
						expr3 = new Bin(BinOp.Add, expr3, new Const(num4 / 2));
					}
					return new StringChar(baseExpr, expr3);
				}
			}
			return null;
		}
		if (list.Count != 0 || typeRef2.TypeDef < 0)
		{
			return null;
		}
		code = typeRef2.Code;
		if (((uint)(code - 17) > 1u && code != 21) || 1 == 0)
		{
			return null;
		}
		TypeLayout layout = ctx.Model.Layout(typeRef2);
		List<FieldSlot> list3 = FieldPath(ctx, layout, (int)d.Constant, bytes, new List<FieldSlot>());
		if (list3 == null)
		{
			return null;
		}
		Expr expr4 = baseExpr;
		for (int num5 = 0; num5 < list3.Count; num5++)
		{
			expr4 = new FieldAccess(expr4, list3[num5].FieldIndex, (num5 == list3.Count - 1) ? bytes : list3[num5].Size);
		}
		return expr4;
	}

	private static Expr StripIndex(Expr e)
	{
		while (e is Ext { FromBits: 32 } ext)
		{
			e = ((ext.A is Trunc trunc) ? trunc.A : ext.A);
		}
		return e;
	}

	private static List<FieldSlot>? FieldPath(LoweringContext ctx, TypeLayout layout, int off, int bytes, List<FieldSlot> prefix, int depth = 0)
	{
		if (depth > 4)
		{
			return null;
		}
		FieldSlot fieldSlot = layout.InstanceAt(off);
		if (fieldSlot != null && (bytes <= fieldSlot.Size || fieldSlot.Size == 0))
		{
			TypeRef type = fieldSlot.Type;
			if (bytes < fieldSlot.Size && (type.Code == 17 || type.Code == 21) && type.IsValueType && type.TypeDef >= 0 && !ctx.P.Types[type.TypeDef].IsEnum)
			{
				List<FieldSlot> list = FieldPath(ctx, ctx.Model.Layout(type), 0, bytes, new List<FieldSlot>(prefix) { fieldSlot }, depth + 1);
				if (list != null)
				{
					return list;
				}
			}
			return new List<FieldSlot>(prefix) { fieldSlot };
		}
		FieldSlot fieldSlot2 = layout.InstanceCovering(off);
		if (fieldSlot2 != null && (fieldSlot2.Type.Code == 17 || fieldSlot2.Type.Code == 21) && fieldSlot2.Type.IsValueType && fieldSlot2.Type.TypeDef >= 0)
		{
			return FieldPath(ctx, ctx.Model.Layout(fieldSlot2.Type), off - fieldSlot2.Offset, bytes, new List<FieldSlot>(prefix) { fieldSlot2 }, depth + 1);
		}
		return null;
	}

	public static bool SplitWideConstantStores(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block block in ctx.Fn.Blocks)
		{
			for (int i = 0; i < block.Stmts.Count; i++)
			{
				Stmt stmt = block.Stmts[i];
				StoreStmt st = stmt as StoreStmt;
				if (st == null || st.IsLValue)
				{
					continue;
				}
				int bytes = st.Bytes;
				if (bytes < 2 || bytes > 8)
				{
					continue;
				}
				Expr expr = Simplify.Fold(st.Value);
				ulong bits;
				if (!(expr is Const obj))
				{
					if (!(expr is FConst fConst) || !st.IsFloat)
					{
						continue;
					}
					bits = (ulong)(fConst.IsDouble ? BitConverter.DoubleToInt64Bits(fConst.Value) : ((uint)BitConverter.SingleToInt32Bits((float)fConst.Value)));
				}
				else
				{
					bits = (ulong)obj.Value;
				}
				AddressTerms addressTerms = Decompose(st.Address);
				(Expr, long)? tuple = null;
				foreach (var term in addressTerms.Terms)
				{
					if (term.Coeff == 1 && IsObjectLike(TypeOf(ctx, term.Expr)))
					{
						tuple = term;
						break;
					}
				}
				if (!tuple.HasValue || addressTerms.Terms.Count != 1)
				{
					continue;
				}
				TypeRef typeRef = TypeOf(ctx, tuple.Value.Item1).Ref;
				bool flag = typeRef == null || typeRef.TypeDef < 0;
				if (!flag)
				{
					byte code = typeRef.Code;
					bool flag2 = (((uint)(code - 17) <= 1u || code == 21) ? true : false);
					flag = !flag2;
				}
				if (flag)
				{
					continue;
				}
				TypeLayout layout = ctx.Model.Layout(typeRef);
				int start = (int)addressTerms.Constant;
				if (FieldPath(ctx, layout, start, st.Bytes, new List<FieldSlot>()) == null)
				{
					List<Stmt> list = SplitConstant(st, bits, layout, start, (FieldSlot f) => (f.Offset != start) ? new Bin(BinOp.Add, st.Address, new Const(f.Offset - start)) : st.Address, block);
					if (list != null)
					{
						block.Stmts.RemoveAt(i);
						block.Stmts.InsertRange(i, list);
						i += list.Count - 1;
						result = true;
					}
				}
			}
		}
		return result;
	}

	internal static List<Stmt>? SplitConstant(StoreStmt st, ulong bits, TypeLayout layout, int start, Func<FieldSlot, Expr> addressOf, Block b)
	{
		int end = start + st.Bytes;
		List<FieldSlot> list = new List<FieldSlot>();
		bool flag = true;
		int pos = start;
		while (pos < end && flag)
		{
			FieldSlot fieldSlot = layout.InstanceAt(pos);
			if (fieldSlot == null)
			{
				int num = (from x in layout.Instance
					where x.Offset > pos && x.Offset < end
					select x.Offset).DefaultIfEmpty(end).Min();
				flag = ((bits >> (pos - start) * 8) & (ulong)((num - pos >= 8) ? (-1) : ((1L << (num - pos) * 8) - 1))) == 0;
				pos = num;
				continue;
			}
			int size = fieldSlot.Size;
			bool flag2 = (((uint)(size - 1) <= 1u || size == 4 || size == 8) ? true : false);
			flag = flag2 && fieldSlot.Type.IsPrimitive && pos + fieldSlot.Size <= end;
			if (flag)
			{
				list.Add(fieldSlot);
				pos += fieldSlot.Size;
			}
		}
		if (!flag || list.Count < ((bits == 0L) ? 1 : 2))
		{
			return null;
		}
		List<Stmt> list2 = new List<Stmt>();
		foreach (FieldSlot item in list)
		{
			int num2 = (item.Offset - start) * 8;
			ulong num3 = (bits >> num2) & (ulong)((item.Size == 8) ? (-1) : ((1L << item.Size * 8) - 1));
			byte code = item.Type.Code;
			bool flag2 = (uint)(code - 12) <= 1u;
			bool isFloat = flag2;
			list2.Add(new StoreStmt(value: (item.Type.Code != 12) ? ((item.Type.Code != 13) ? ((Expr)new Const(item.Type.Code switch
			{
				4 => (sbyte)num3, 
				6 => (short)num3, 
				8 => (int)num3, 
				_ => (long)num3, 
			}, (item.Size == 8) ? 64 : 32)) : ((Expr)new FConst(BitConverter.Int64BitsToDouble((long)num3), IsDouble: true))) : new FConst(BitConverter.Int32BitsToSingle((int)num3), IsDouble: false), addr: addressOf(item), bytes: item.Size, isFloat: isFloat)
			{
				Addr = st.Addr,
				Block = b
			});
		}
		return list2;
	}

	private static bool IsSingleFloat(Expr e)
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
				goto IL_00f0;
			}
		}
		else if (e is FUn fUn)
		{
			if (!fUn.IsDouble)
			{
				goto IL_00f0;
			}
		}
		else if (e is Trunc trunc)
		{
			if (trunc.Width == 32)
			{
				return true;
			}
		}
		else if (e is Load load)
		{
			if (load.IsFloat && load.Bytes == 4)
			{
				return true;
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
			if (e is FieldAccess { Bytes: 4 })
			{
				return true;
			}
		}
		return false;
		IL_00f0:
		return true;
	}

	public static bool ExpandPackedStores(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block block in ctx.Fn.Blocks)
		{
			for (int i = 0; i < block.Stmts.Count; i++)
			{
				if (!(block.Stmts[i] is StoreStmt { IsLValue: false } storeStmt))
				{
					continue;
				}
				Expr expr = Simplify.Fold(storeStmt.Value);
				if (storeStmt.IsFloat && storeStmt.Bytes == 8 && IsSingleFloat(expr))
				{
					block.Stmts[i] = new StoreStmt(storeStmt.Address, expr, 4, isFloat: true)
					{
						Addr = storeStmt.Addr,
						Block = block,
						IsLValue = false
					};
					result = true;
				}
				else if (expr is Pack pack)
				{
					int num = Math.Min(pack.Lanes.Count, storeStmt.Bytes / 4);
					List<Stmt> list = new List<Stmt>();
					for (int j = 0; j < num; j++)
					{
						list.Add(new StoreStmt((j == 0) ? storeStmt.Address : new Bin(BinOp.Add, storeStmt.Address, new Const(4 * j)), pack.Lanes[j], 4, isFloat: true)
						{
							Addr = storeStmt.Addr,
							Block = block
						});
					}
					block.Stmts.RemoveAt(i);
					block.Stmts.InsertRange(i, list);
					i += list.Count - 1;
					result = true;
				}
			}
		}
		return result;
	}

	public static bool CollapseStructStores(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block block in ctx.Fn.Blocks)
		{
			for (int i = 0; i < block.Stmts.Count; i++)
			{
				if (!(block.Stmts[i] is StoreStmt { IsLValue: not false, Address: FieldAccess address } storeStmt))
				{
					continue;
				}
				Expr expr = address.Object;
				TypeRef typeRef = TypeOf(ctx, expr).Ref;
				if (typeRef == null || typeRef.TypeDef < 0 || !typeRef.IsValueType)
				{
					continue;
				}
				TypeLayout typeLayout = ctx.Model.Layout(typeRef);
				List<FieldSlot> instance = typeLayout.Instance;
				if (instance.Count < 2 || instance.Count > 8 || i + instance.Count > block.Stmts.Count)
				{
					continue;
				}
				Expr expr2 = null;
				bool flag = true;
				int num = 0;
				while (num < instance.Count && flag)
				{
					if (!(block.Stmts[i + num] is StoreStmt { IsLValue: not false, Address: FieldAccess address2 } storeStmt2) || !address2.Object.Equals(expr) || address2.FieldIndex != instance[num].FieldIndex)
					{
						flag = false;
						break;
					}
					Expr value;
					if (storeStmt2.Value is VarRef varRef)
					{
						Var var = varRef.Var;
						if (var != null && var.Def is Assign assign && assign.Value is FieldAccess)
						{
							value = assign.Value;
							goto IL_01a6;
						}
					}
					value = storeStmt2.Value;
					goto IL_01a6;
					IL_01fc:
					Expr expr3 = null;
					goto IL_01ff;
					IL_01ff:
					Expr expr4 = expr3;
					if ((object)expr4 == null || ((object)expr2 != null && !expr2.Equals(expr4)))
					{
						flag = false;
						break;
					}
					expr2 = expr4;
					num++;
					continue;
					IL_01a6:
					Expr expr5 = value;
					if (!(expr5 is StructPart structPart))
					{
						if (!(expr5 is FieldAccess fieldAccess) || fieldAccess.FieldIndex != instance[num].FieldIndex)
						{
							goto IL_01fc;
						}
						expr3 = fieldAccess.Object;
					}
					else
					{
						if (structPart.Index != num)
						{
							goto IL_01fc;
						}
						expr3 = structPart.Struct;
					}
					goto IL_01ff;
				}
				if (flag && (object)expr2 != null)
				{
					StoreStmt item = new StoreStmt(expr, expr2, typeLayout.Size)
					{
						IsLValue = true,
						Addr = storeStmt.Addr,
						Block = block
					};
					block.Stmts.RemoveRange(i, instance.Count);
					block.Stmts.Insert(i, item);
					result = true;
				}
			}
		}
		return result;
	}

	public static bool LowerBlockCopies(LoweringContext ctx)
	{
		bool result = false;
		Var var = default(Var);
		foreach (Block block in ctx.Fn.Blocks)
		{
			for (int num = 0; num < block.Stmts.Count; num++)
			{
				StoreStmt storeStmt = block.Stmts[num] as StoreStmt;
				bool flag;
				if (storeStmt != null && !storeStmt.IsLValue && storeStmt.IsFloat)
				{
					int bytes = storeStmt.Bytes;
					if ((bytes == 8 || bytes == 16) && storeStmt.Value is VarRef varRef)
					{
						var = varRef.Var;
						flag = true;
						goto IL_0087;
					}
				}
				flag = false;
				goto IL_0087;
				IL_0087:
				if (flag && var.Def is Assign { Value: Load { IsFloat: not false } value } assign && assign.Block == block && value.Bytes == storeStmt.Bytes)
				{
					int num2 = block.Stmts.IndexOf(assign);
					if (num2 >= 0 && num2 <= num)
					{
						bool flag2 = true;
						for (int i = num2 + 1; i < num && flag2; i++)
						{
							flag2 = block.Stmts[i] is Assign assign2 && !ExprUtil.HasCall(assign2.Value);
						}
						if (flag2 && CountUses(ctx.Fn, var) == 1)
						{
							AddressTerms addressTerms = TermsOf(ctx, value.Addr);
							AddressTerms addressTerms2 = TermsOf(ctx, storeStmt.Address);
							List<(CopyPart, int)> list = CopiedFields(ctx, addressTerms2, storeStmt.Bytes) ?? CopiedFields(ctx, addressTerms, storeStmt.Bytes);
							if (list == null)
							{
								if (Simplify.Fold(value.Addr) is StackAddr stackAddr && Simplify.Fold(storeStmt.Address) is StackAddr stackAddr2)
								{
									List<Stmt> list2 = new List<Stmt>();
									for (int j = 0; j < storeStmt.Bytes; j += 4)
									{
										list2.Add(new StoreStmt(new StackAddr(stackAddr2.Offset + j), new Load(new StackAddr(stackAddr.Offset + j), 4, Signed: false, IsFloat: true), 4, isFloat: true)
										{
											Addr = storeStmt.Addr,
											Block = block
										});
									}
									block.Stmts.RemoveAt(num);
									block.Stmts.InsertRange(num, list2);
									block.Stmts.Remove(assign);
									num += list2.Count - 2;
									result = true;
								}
							}
							else
							{
								List<Stmt> list3 = new List<Stmt>();
								bool flag3 = true;
								foreach (var item3 in list)
								{
									CopyPart item = item3.Item1;
									int item2 = item3.Item2;
									bool isFloat = item.IsFloat;
									AddressTerms addressTerms3 = new AddressTerms
									{
										Constant = addressTerms.Constant + item2
									};
									addressTerms3.Terms.AddRange(addressTerms.Terms);
									AddressTerms addressTerms4 = new AddressTerms
									{
										Constant = addressTerms2.Constant + item2
									};
									addressTerms4.Terms.AddRange(addressTerms2.Terms);
									Expr expr = LowerAccess(ctx, addressTerms3, item.Size, isFloat, signed: false, isStore: false, allowPack: false);
									Expr expr2 = LowerAccess(ctx, addressTerms4, item.Size, isFloat, signed: false, isStore: true, allowPack: false);
									if ((object)expr == null && (object)expr2 == null)
									{
										flag3 = false;
										break;
									}
									if ((object)expr == null)
									{
										expr = new Load((addressTerms.Terms.Count == 0) ? new Const(addressTerms.Constant + item2) : AddOffset(value.Addr, item2), item.Size, Signed: false, isFloat);
									}
									Expr addr = expr2 ?? AddOffset(storeStmt.Address, item2);
									list3.Add(new StoreStmt(addr, expr, item.Size, isFloat)
									{
										IsLValue = ((object)expr2 != null),
										Addr = storeStmt.Addr,
										Block = block
									});
								}
								if (flag3)
								{
									block.Stmts.RemoveAt(num);
									block.Stmts.InsertRange(num, list3);
									block.Stmts.Remove(assign);
									num += list3.Count - 2;
									result = true;
								}
							}
						}
					}
				}
			}
		}
		return result;
	}

	private static AddressTerms TermsOf(LoweringContext ctx, Expr addr)
	{
		AddressTerms addressTerms = Decompose(addr);
		if (addressTerms.Terms.Count == 1 && addressTerms.Terms[0].Coeff == 1 && addressTerms.Terms[0].Expr is StackAddr stackAddr)
		{
			int rel;
			StackLocal stackLocal = LocalCovering(ctx, stackAddr.Offset + addressTerms.Constant, 1, out rel);
			if (stackLocal != null)
			{
				return new AddressTerms
				{
					Constant = rel,
					Terms = { ((Expr)new VarRef(stackLocal.Var), 1L) }
				};
			}
		}
		return addressTerms;
	}

	private static Expr AddOffset(Expr addr, int rel)
	{
		if (rel != 0)
		{
			return new Bin(BinOp.Add, addr, new Const(rel));
		}
		return addr;
	}

	private static int CountUses(IrFunction fn, Var v)
	{
		int n = 0;
		foreach (Block block in fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				foreach (Expr item in stmt.Operands())
				{
					ExprUtil.Visit(item, delegate(Expr e)
					{
						if (e is VarRef varRef && varRef.Var == v)
						{
							n++;
						}
					});
				}
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Expr value in phi.Inputs.Values)
				{
					ExprUtil.Visit(value, delegate(Expr e)
					{
						if (e is VarRef varRef && varRef.Var == v)
						{
							n++;
						}
					});
				}
			}
		}
		return n;
	}

	private static List<(CopyPart Field, int Rel)>? CopiedFields(LoweringContext ctx, AddressTerms d, int bytes)
	{
		(Expr, long)? tuple = null;
		foreach (var term in d.Terms)
		{
			if (term.Coeff == 1 && IsObjectLike(TypeOf(ctx, term.Expr)))
			{
				tuple = term;
				break;
			}
		}
		if (!tuple.HasValue || d.Terms.Count != 1)
		{
			return null;
		}
		TypeRef typeRef = TypeOf(ctx, tuple.Value.Item1).Ref;
		bool flag = typeRef == null || typeRef.TypeDef < 0;
		if (!flag)
		{
			byte code = typeRef.Code;
			bool flag2 = (((uint)(code - 17) <= 1u || code == 21) ? true : false);
			flag = !flag2;
		}
		if (flag)
		{
			return null;
		}
		int num = (int)d.Constant;
		int end = num + bytes;
		List<(CopyPart, int)> list = new List<(CopyPart, int)>();
		if (!CollectLeaves(ctx, ctx.Model.Layout(typeRef), 0, num, end, list, 0))
		{
			return null;
		}
		if (list.Count != 0)
		{
			return list;
		}
		return null;
	}

	private static bool CollectLeaves(LoweringContext ctx, TypeLayout layout, int baseOff, int start, int end, List<(CopyPart, int)> acc, int depth)
	{
		if (depth > 4)
		{
			return false;
		}
		bool flag2;
		foreach (FieldSlot item in layout.Instance)
		{
			int num = baseOff + item.Offset;
			if (item.Size <= 0 || num + item.Size <= start || num >= end)
			{
				continue;
			}
			bool num2 = num >= start && num + item.Size <= end;
			bool flag = (item.Type.Code == 17 || item.Type.Code == 21) && item.Type.IsValueType && item.Type.TypeDef >= 0 && !ctx.P.Types[item.Type.TypeDef].IsEnum;
			if (num2)
			{
				int size = item.Size;
				flag2 = (((uint)(size - 1) <= 1u || size == 4 || size == 8) ? true : false);
				if (flag2 || flag)
				{
					size = item.Size;
					byte code = item.Type.Code;
					bool isFloat = (uint)(code - 12) <= 1u;
					acc.Add((new CopyPart(size, isFloat), num - start));
					continue;
				}
				flag2 = false;
			}
			else if (flag)
			{
				if (CollectLeaves(ctx, ctx.Model.Layout(item.Type), num, start, end, acc, depth + 1))
				{
					continue;
				}
				flag2 = false;
			}
			else
			{
				flag2 = false;
			}
			goto IL_0180;
		}
		return true;
		IL_0180:
		return flag2;
	}

	public static bool ResolveVirtualCalls(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block item in new Cfg(ctx.Fn).Rpo)
		{
			for (int i = 0; i < item.Stmts.Count; i++)
			{
				if (!(item.Stmts[i] is CallStmt { Resolved: false, Target: IndirectTarget target } callStmt))
				{
					continue;
				}
				Expr expr = See(target.Address);
				int? num = null;
				if (expr is Load { Addr: InterfaceInvokeData addr, Bytes: 8 })
				{
					int typeDef = ctx.P.TypeTable.Get(addr.InterfaceType).TypeDef;
					num = MethodWithSlot(ctx, typeDef, addr.Slot, interfaceOnly: true);
				}
				else if (expr is Load load2)
				{
					Expr addr2 = load2.Addr;
					if (load2.Bytes == 8)
					{
						AddressTerms addressTerms = Decompose(addr2);
						if (addressTerms.Terms.Count == 1 && addressTerms.Terms[0].Coeff == 1 && addressTerms.Terms[0].Expr is Load load3)
						{
							Expr addr3 = load3.Addr;
							if (load3.Bytes == 8 && addressTerms.Constant >= ctx.Env.Class.VtableStart && (addressTerms.Constant - ctx.Env.Class.VtableStart) % 16 == 0L)
							{
								CsType csType = TypeOf(ctx, addr3);
								int slot = (int)((addressTerms.Constant - ctx.Env.Class.VtableStart) / 16);
								TypeRef typeRef = csType.Ref;
								if (typeRef != null && typeRef.TypeDef >= 0)
								{
									num = MethodWithSlot(ctx, typeRef.TypeDef, slot, interfaceOnly: false);
								}
							}
						}
					}
				}
				if (!num.HasValue && TryResolveDelegateInvoke(ctx, item, i, callStmt, target))
				{
					result = true;
				}
				else if (num.HasValue)
				{
					int valueOrDefault = num.GetValueOrDefault();
					MethodSig methodSig = SigFor(ctx, valueOrDefault, null, (callStmt.RegArgs.Count > 0) ? callStmt.RegArgs[0] : null);
					List<ArgSlot> slots = ctx.Model.AssignArguments(methodSig);
					List<Expr> args = BuildArgs(ctx, callStmt, methodSig, slots);
					CallExpr call = new CallExpr(new VirtualTarget(valueOrDefault, ctx.P.Types[methodSig.DeclaringType].IsInterface), args, ReturnBits(ctx, methodSig));
					FinishCall(ctx, item, i, callStmt, call, methodSig.Return);
					result = true;
				}
			}
		}
		return result;
	}

	private static Expr DefValue(Expr e)
	{
		if (e is VarRef varRef)
		{
			Var var = varRef.Var;
			if (var != null && var.Def is Assign assign)
			{
				return assign.Value;
			}
		}
		return e;
	}

	private static bool TryResolveDelegateInvoke(LoweringContext ctx, Block b, int index, CallStmt c, IndirectTarget it)
	{
		if (!(DefValue(it.Address) is FieldAccess fieldAccess) || ctx.P.Meta.GetString(ctx.P.Meta.Fields[fieldAccess.FieldIndex].NameIndex) != "invoke_impl")
		{
			return false;
		}
		TypeRef typeRef = TypeOf(ctx, fieldAccess.Object).Ref;
		if (typeRef == null || typeRef.TypeDef < 0 || !ctx.Model.Ancestors(typeRef.TypeDef).Any((int t) => ctx.Model.IsSystemType(t, "MulticastDelegate")))
		{
			return false;
		}
		int num = ctx.Env.FindMethod(typeRef.TypeDef, "Invoke");
		if (num < 0)
		{
			return false;
		}
		MethodSig methodSig = ctx.Model.SigInstantiated(num, typeRef.Args);
		List<ArgSlot> slots = ctx.Model.AssignArguments(methodSig);
		List<Expr> list = BuildArgs(ctx, c, methodSig, slots);
		list[0] = fieldAccess.Object;
		FinishCall(ctx, b, index, c, new CallExpr(new VirtualTarget(num, Interface: false), list, ReturnBits(ctx, methodSig)), methodSig.Return);
		return true;
	}

	private static int? MethodWithSlot(LoweringContext ctx, int typeDef, int slot, bool interfaceOnly)
	{
		if (typeDef < 0)
		{
			return null;
		}
		int[] array = ctx.Model.Ancestors(typeDef);
		foreach (int num in array)
		{
			TypeDef typeDef2 = ctx.P.Meta.Types[num];
			for (int j = 0; j < typeDef2.MethodCount; j++)
			{
				int num2 = typeDef2.MethodStart + j;
				MethodDef methodDef = ctx.P.Meta.Methods[num2];
				if (methodDef.Slot == slot && (methodDef.Flags & 0x40) != 0)
				{
					return num2;
				}
			}
			if (interfaceOnly)
			{
				break;
			}
		}
		return null;
	}

	public static void FinishIndirectCalls(LoweringContext ctx)
	{
		foreach (Block item in new Cfg(ctx.Fn).Rpo)
		{
			for (int i = 0; i < item.Stmts.Count; i++)
			{
				if (item.Stmts[i] is CallStmt { Resolved: false, Target: IndirectTarget target } callStmt)
				{
					List<Expr> args = GuessArgs(ctx, callStmt);
					FinishCall(ctx, item, i, callStmt, new CallExpr(target, args), null);
				}
			}
		}
	}

	public static bool MergeConstructors(LoweringContext ctx)
	{
		bool result = false;
		foreach (Block block in ctx.Fn.Blocks)
		{
			for (int i = 0; i < block.Stmts.Count; i++)
			{
				if (!(block.Stmts[i] is Assign { Value: NewObject value } assign))
				{
					continue;
				}
				Var v = assign.Dst;
				for (int j = i + 1; j < block.Stmts.Count; j++)
				{
					Stmt stmt = block.Stmts[j];
					if (stmt is ExprStmt { Value: CallExpr { Target: ManagedTarget target } value2 } && value2.Args.Count > 0 && value2.Args[0] is VarRef varRef && varRef.Var == v && ctx.P.Methods[target.MethodIndex].Name == ".ctor")
					{
						assign.Value = new NewWithCtor(value.TypeIndex, target.MethodIndex, value2.Args.Skip(1).ToList());
						block.Stmts.RemoveAt(j);
						result = true;
						break;
					}
					bool uses = false;
					foreach (Expr item in stmt.Operands())
					{
						ExprUtil.Visit(item, delegate(Expr n)
						{
							if (n is VarRef varRef2 && varRef2.Var == v)
							{
								uses = true;
							}
						});
					}
					if (uses)
					{
						break;
					}
				}
			}
		}
		return result;
	}

	public static Expr See(Expr e, int depth = 6)
	{
		if (depth <= 0)
		{
			return e;
		}
		return ExprUtil.Map(e, delegate(Expr n)
		{
			if (n is VarRef varRef)
			{
				Var var = varRef.Var;
				if (var != null && var.Def is Assign assign && (object)assign.Value != varRef)
				{
					return See(assign.Value, depth - 1);
				}
			}
			return n;
		});
	}

	public static void SetupParameters(LoweringContext ctx)
	{
		IrFunction fn = ctx.Fn;
		if (ctx.IsNative)
		{
			SetupNativeParameters(ctx);
			return;
		}
		ctx.Args = ctx.Model.AssignArguments(ctx.Sig);
		Dictionary<Var, Expr> map = new Dictionary<Var, Expr>();
		for (int i = 0; i < ctx.Args.Count; i++)
		{
			ArgSlot argSlot = ctx.Args[i];
			CsType csType = ctx.Model.ToCs(argSlot.Type);
			Var var = new Var(RegClass.Int, -1000 - i, 0)
			{
				Name = ((argSlot.Name == "this") ? "this" : Sanitize(argSlot.Name)),
				Type = csType,
				Bits = (csType.IsFloating ? csType.Bits : 64)
			};
			ctx.ParamVars.Add(var);
			ctx.Types[var] = csType;
			ArgLoc loc = argSlot.Loc;
			if (!(loc is IntRegLoc intRegLoc))
			{
				if (!(loc is IndirectLoc indirectLoc))
				{
					if (!(loc is IntPairLoc intPairLoc))
					{
						if (!(loc is FloatRegLoc floatRegLoc))
						{
							if (!(loc is HfaLoc hfaLoc))
							{
								if (loc is StackLoc stackLoc)
								{
									StackLoc stackLoc2 = stackLoc;
									if (fn.EntryVars.TryGetValue((RegClass.Stack, stackLoc2.Offset), out Var value))
									{
										map[value] = new VarRef(var);
									}
								}
								continue;
							}
							HfaLoc hfaLoc2 = hfaLoc;
							for (int j = 0; j < hfaLoc2.Count; j++)
							{
								if (fn.EntryVars.TryGetValue((RegClass.Float, hfaLoc2.FirstReg + j), out Var value2))
								{
									map[value2] = new StructPart(new VarRef(var), j, hfaLoc2.IsDouble);
								}
							}
						}
						else
						{
							FloatRegLoc floatRegLoc2 = floatRegLoc;
							if (fn.EntryVars.TryGetValue((RegClass.Float, floatRegLoc2.Reg), out Var value3))
							{
								map[value3] = new VarRef(var);
							}
						}
						continue;
					}
					IntPairLoc intPairLoc2 = intPairLoc;
					for (int k = 0; k < intPairLoc2.Count; k++)
					{
						if (fn.EntryVars.TryGetValue((RegClass.Int, intPairLoc2.FirstReg + k), out Var value4))
						{
							map[value4] = new StructPart(new VarRef(var), k, IsDouble: false);
						}
					}
				}
				else
				{
					IndirectLoc indirectLoc2 = indirectLoc;
					if (fn.EntryVars.TryGetValue((RegClass.Int, indirectLoc2.Reg), out Var value5))
					{
						map[value5] = new VarRef(var);
					}
				}
			}
			else
			{
				IntRegLoc intRegLoc2 = intRegLoc;
				if (fn.EntryVars.TryGetValue((RegClass.Int, intRegLoc2.Reg), out Var value6))
				{
					map[value6] = new VarRef(var);
				}
			}
		}
		foreach (var (tuple2, key) in fn.EntryVars)
		{
			if (!map.ContainsKey(key) && tuple2.Item1 != RegClass.Flags)
			{
				bool flag = tuple2.Item1 == RegClass.Int;
				if (flag)
				{
					int item = tuple2.Item2;
					bool flag2 = (uint)(item - 29) <= 2u;
					flag = flag2;
				}
				if (flag)
				{
					map[key] = new Undef();
				}
				else
				{
					map[key] = new Undef();
				}
			}
		}
		if (map.Count == 0)
		{
			return;
		}
		foreach (Block block in fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				stmt.MapExprs(Apply);
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Block item2 in phi.Inputs.Keys.ToList())
				{
					phi.Inputs[item2] = Apply(phi.Inputs[item2]);
				}
			}
		}
		Expr Apply(Expr e)
		{
			Expr value7;
			return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !map.TryGetValue(varRef.Var, out value7)) ? n : value7);
		}
	}

	private static void SetupNativeParameters(LoweringContext ctx)
	{
		IrFunction fn = ctx.Fn;
		Dictionary<Var, Expr> map = new Dictionary<Var, Expr>();
		int num = 0;
		foreach (KeyValuePair<(RegClass, int), Var> item3 in from kv in fn.EntryVars
			orderby kv.Key.Item1, kv.Key.Item2
			select kv)
		{
			item3.Deconstruct(out var key, out var value);
			(RegClass, int) tuple = key;
			RegClass item = tuple.Item1;
			int item2 = tuple.Item2;
			Var key2 = value;
			if ((item == RegClass.Int && item2 >= 0 && item2 < 8) || (item == RegClass.Float && item2 >= 0 && item2 < 8))
			{
				CsType csType = ((item == RegClass.Float) ? CsType.Single : CsType.Int64);
				Var var = new Var(RegClass.Int, -1000 - num++, 0)
				{
					Name = ((item == RegClass.Float) ? $"f{item2}" : $"a{item2}"),
					Type = csType,
					Bits = ((item == RegClass.Float) ? 32 : 64)
				};
				ctx.ParamVars.Add(var);
				ctx.Types[var] = csType;
				map[key2] = new VarRef(var);
			}
			else if (item != RegClass.Flags)
			{
				map[key2] = new Undef();
			}
		}
		if (map.Count == 0)
		{
			return;
		}
		foreach (Block block in fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				stmt.MapExprs(Apply);
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Block item4 in phi.Inputs.Keys.ToList())
				{
					phi.Inputs[item4] = Apply(phi.Inputs[item4]);
				}
			}
		}
		Expr Apply(Expr e)
		{
			Expr value2;
			return ExprUtil.Map(e, (Expr n) => (!(n is VarRef varRef) || !map.TryGetValue(varRef.Var, out value2)) ? n : value2);
		}
	}

	public static string Sanitize(string name)
	{
		if (name.Length == 0)
		{
			return "_";
		}
		string text = new string(name.Select((char c) => (!char.IsLetterOrDigit(c) && c != '_') ? '_' : c).ToArray());
		if (char.IsDigit(text[0]))
		{
			text = "_" + text;
		}
		if (!CSharpKeywords.Contains(text))
		{
			return text;
		}
		return "@" + text;
	}

	public static void LowerReturns(LoweringContext ctx)
	{
		if (ctx.IsNative)
		{
			foreach (Block block in ctx.Fn.Blocks)
			{
				if (block.Term is Return obj)
				{
					obj.Value = ((obj.RegValues.Count > 0 && !(obj.RegValues[0] is Undef)) ? obj.RegValues[0] : null);
					obj.RegValues = new List<Expr>();
				}
			}
			return;
		}
		MethodSig sig = ctx.Sig;
		int size;
		TypeLayout layout;
		Il2CppModel.PassKind passKind = ctx.Model.Classify(sig.Return, out size, out layout);
		foreach (Block block2 in ctx.Fn.Blocks)
		{
			if (!(block2.Term is Return obj2))
			{
				continue;
			}
			List<Expr> regValues = obj2.RegValues;
			Expr value = null;
			switch (passKind)
			{
			case Il2CppModel.PassKind.Int:
				value = ((regValues.Count > 0) ? regValues[0] : null);
				break;
			case Il2CppModel.PassKind.Float:
				value = ((regValues.Count > 2) ? Scalar32(regValues[2]) : null);
				break;
			case Il2CppModel.PassKind.Double:
				value = ((regValues.Count > 2) ? regValues[2] : null);
				break;
			case Il2CppModel.PassKind.Hfa:
			{
				List<Expr> list = new List<Expr>();
				for (int i = 0; i < layout.HfaCount && 2 + i < regValues.Count; i++)
				{
					list.Add(layout.HfaDouble ? regValues[2 + i] : Scalar32(regValues[2 + i]));
				}
				value = new MakeStruct(ctx.Model.ToCs(sig.Return), list);
				break;
			}
			case Il2CppModel.PassKind.SmallStruct:
				value = new MakeStruct(ctx.Model.ToCs(sig.Return), regValues.Take(2).ToList());
				break;
			}
			obj2.Value = value;
			obj2.RegValues = new List<Expr>();
		}
	}

	public static void ForwardStackStores(LoweringContext ctx)
	{
		foreach (Block block in ctx.Fn.Blocks)
		{
			Dictionary<(long Off, int Bytes), (Expr Value, bool IsFloat)> known = new Dictionary<(long, int), (Expr, bool)>();
			foreach (Stmt stmt in block.Stmts)
			{
				stmt.MapExprs((Expr e) => ExprUtil.Map(e, delegate(Expr n)
				{
					if (n is Load { Addr: StackAddr addr } load && known.TryGetValue((addr.Offset, load.Bytes), out (Expr, bool) value) && value.Item2 == load.IsFloat)
					{
						if (load.IsFloat)
						{
							return value.Item1;
						}
						object obj;
						if (load.Bytes == 8)
						{
							(obj, _) = value;
						}
						else
						{
							obj = new Trunc(value.Item1, load.Bytes * 8);
						}
						Expr expr = (Expr)obj;
						if (load.Bytes != 8)
						{
							return new Ext(load.Signed, load.Bytes * 8, expr);
						}
						return expr;
					}
					return n;
				}));
				if (stmt is StoreStmt storeStmt)
				{
					if (storeStmt.Address is StackAddr stackAddr)
					{
						foreach (var item in known.Keys.ToList())
						{
							if (item.Off < stackAddr.Offset + storeStmt.Bytes && stackAddr.Offset < item.Off + item.Bytes)
							{
								known.Remove(item);
							}
						}
						known[(stackAddr.Offset, storeStmt.Bytes)] = (storeStmt.Value, storeStmt.IsFloat);
						continue;
					}
				}
				else if (!(stmt is AsmStmt))
				{
					if ((stmt is CallStmt || stmt is ExprStmt || (stmt is Assign assign && assign.Value is CallExpr)) && stmt.Operands().Any((Expr op) => MentionsStackAddress(op)))
					{
						known.Clear();
					}
					continue;
				}
				known.Clear();
			}
		}
		for (int num = 0; num < 8; num++)
		{
			List<(long Off, int Bytes)> reads = new List<(long, int)>();
			List<long> escapes = new List<long>();
			foreach (Block block2 in ctx.Fn.Blocks)
			{
				foreach (Stmt stmt2 in block2.Stmts)
				{
					if (stmt2 is StoreStmt storeStmt2 && storeStmt2.Address is StackAddr)
					{
						Walk(storeStmt2.Value);
						continue;
					}
					foreach (Expr item2 in stmt2.Operands())
					{
						Walk(item2);
					}
				}
			}
			bool flag = false;
			foreach (Block block3 in ctx.Fn.Blocks)
			{
				flag |= block3.Stmts.RemoveAll(delegate(Stmt s)
				{
					StoreStmt st = s as StoreStmt;
					if (st != null)
					{
						Expr address = st.Address;
						StackAddr sa = address as StackAddr;
						if ((object)sa != null && !reads.Any(((long Off, int Bytes) r) => r.Off < sa.Offset + st.Bytes && sa.Offset < r.Off + r.Bytes) && !escapes.Any(delegate(long e)
						{
							if (!IsClearing(st.Value))
							{
								if (sa.Offset + st.Bytes > e)
								{
									return sa.Offset < e + 128;
								}
								return false;
							}
							return sa.Offset >= e && sa.Offset < e + 16;
						}))
						{
							return !ctx.Locals.Any((StackLocal l) => sa.Offset < l.Offset + l.Size && l.Offset < sa.Offset + st.Bytes);
						}
					}
					return false;
				}) > 0;
			}
			if (!flag)
			{
				break;
			}
			void Walk(Expr e)
			{
				if (e is Load { Addr: StackAddr addr } load)
				{
					reads.Add((addr.Offset, load.Bytes));
				}
				else
				{
					if (!(e is StackAddr stackAddr2))
					{
						foreach (Expr item3 in ExprUtil.Children(e))
						{
							Walk(item3);
						}
						return;
					}
					escapes.Add(stackAddr2.Offset);
				}
			}
		}
	}

	private static bool IsClearing(Expr value)
	{
		Expr expr = Simplify.Fold(value);
		if (expr is Const obj)
		{
			if (obj.Value == 0L)
			{
				goto IL_0040;
			}
		}
		else if (expr is FConst fConst)
		{
			if (fConst.Value == 0.0)
			{
				goto IL_0040;
			}
		}
		else if (expr is Undef)
		{
			goto IL_0040;
		}
		return false;
		IL_0040:
		return true;
	}

	private static bool MentionsStackAddress(Expr e)
	{
		bool found = false;
		ExprUtil.Visit(See(e), delegate(Expr n)
		{
			if ((n is StackAddr || n is AddrOf) ? true : false)
			{
				found = true;
			}
		});
		return found;
	}

	public static CsType TypeOf(LoweringContext ctx, Expr e)
	{
		Il2CppModel model = ctx.Model;
		if (!(e is VarRef varRef))
		{
			if (!(e is StringLit))
			{
				if (!(e is NewObject newObject))
				{
					if (!(e is NewWithCtor newWithCtor))
					{
						if (!(e is NewArray newArray))
						{
							if (!(e is FieldAccess fa))
							{
								if (!(e is StaticFieldAccess staticFieldAccess))
								{
									if (!(e is NewValue newValue))
									{
										if (!(e is ArrayElem arrayElem))
										{
											if (!(e is ArrayLength) && !(e is StringLength))
											{
												if (!(e is UnboxValue unboxValue))
												{
													if (!(e is StringChar))
													{
														if (!(e is CallExpr ce))
														{
															if (!(e is IsInstOf isInstOf))
															{
																if (!(e is BoxOf))
																{
																	if (!(e is DefaultOf defaultOf))
																	{
																		if (!(e is MakeStruct makeStruct))
																		{
																			if (!(e is StructPart structPart))
																			{
																				if (!(e is Cmp) && !(e is BoolAnd) && !(e is BoolOr) && !(e is BoolNot) && !(e is BoolConst))
																				{
																					if (e is Select obj)
																					{
																						if (obj.IfTrue is Const obj2 && obj2.Value == 1 && obj.IfFalse is Const { Value: 0L })
																						{
																							return CsType.Bool;
																						}
																						CsType csType = TypeOf(ctx, obj.IfTrue);
																						if (!csType.IsKnown)
																						{
																							return TypeOf(ctx, obj.IfFalse);
																						}
																						return csType;
																					}
																					if (!(e is FBin fBin))
																					{
																						if (!(e is FUn fUn))
																						{
																							if (!(e is FConst fConst))
																							{
																								if (!(e is Cvt cvt))
																								{
																									if (!(e is Load load))
																									{
																										if (!(e is Trunc trunc))
																										{
																											if (!(e is Ext ext))
																											{
																												if (!(e is Bin bin))
																												{
																													if (e is Un un)
																													{
																														if (un.Width != 32)
																														{
																															return CsType.Unknown;
																														}
																														return CsType.Int32;
																													}
																													return CsType.Unknown;
																												}
																												CsType csType2 = TypeOf(ctx, bin.A);
																												CsType csType3 = TypeOf(ctx, bin.B);
																												if (bin.Width == 32)
																												{
																													if (csType2.Kind != CsKind.Int || csType2.Bits != 32)
																													{
																														if (csType3.Kind != CsKind.Int || csType3.Bits != 32)
																														{
																															return CsType.Int32;
																														}
																														return csType3;
																													}
																													return csType2;
																												}
																												if (csType2.IsInteger && csType2.Bits == 64)
																												{
																													return csType2;
																												}
																												if (csType3.IsInteger && csType3.Bits == 64 && bin.Op == BinOp.Add)
																												{
																													return csType3;
																												}
																												return CsType.Unknown;
																											}
																											CsType csType4 = TypeOf(ctx, ext.A);
																											if (!csType4.IsKnown)
																											{
																												if (ext.FromBits > 32)
																												{
																													return CsType.Int64;
																												}
																												return CsType.Int32;
																											}
																											return csType4;
																										}
																										CsType csType5 = TypeOf(ctx, trunc.A);
																										if (csType5.IsKnown && csType5.Bits == trunc.Width)
																										{
																											return csType5;
																										}
																										if (trunc.Width != 32)
																										{
																											if (trunc.Width != 16)
																											{
																												if (trunc.Width != 8)
																												{
																													return CsType.Unknown;
																												}
																												return CsType.UInt8;
																											}
																											return CsType.Int16;
																										}
																										return CsType.Int32;
																									}
																									if (!load.IsFloat)
																									{
																										if (load.Bytes != 8)
																										{
																											return IntOfSize(load.Bytes, load.Signed);
																										}
																										return CsType.Unknown;
																									}
																									if (load.Bytes != 8)
																									{
																										return CsType.Single;
																									}
																									return CsType.Double;
																								}
																								switch (cvt.Kind)
																								{
																								case CvtKind.SIntToFloat:
																								case CvtKind.UIntToFloat:
																								case CvtKind.FloatToFloat:
																								case CvtKind.BitsToFloat:
																									return (cvt.ToBits == 64) ? CsType.Double : CsType.Single;
																								case CvtKind.FloatToSInt:
																									return (cvt.ToBits == 64) ? CsType.Int64 : CsType.Int32;
																								case CvtKind.FloatToUInt:
																									return (cvt.ToBits == 64) ? CsType.UInt64 : CsType.UInt32;
																								default:
																									return (cvt.ToBits == 64) ? CsType.Int64 : CsType.Int32;
																								}
																							}
																							if (!fConst.IsDouble)
																							{
																								return CsType.Single;
																							}
																							return CsType.Double;
																						}
																						if (!fUn.IsDouble)
																						{
																							return CsType.Single;
																						}
																						return CsType.Double;
																					}
																					if (!fBin.IsDouble)
																					{
																						return CsType.Single;
																					}
																					return CsType.Double;
																				}
																				return CsType.Bool;
																			}
																			if (!structPart.IsDouble)
																			{
																				return CsType.Single;
																			}
																			return CsType.Double;
																		}
																		return makeStruct.Type;
																	}
																	return defaultOf.Type;
																}
																return CsType.Object;
															}
															return model.ToCs(ctx.P.TypeTable.Get(isInstOf.TypeIndex));
														}
														return CallType(ctx, ce);
													}
													return CsType.Char;
												}
												if (!unboxValue.IsFloat)
												{
													return IntOfSize(unboxValue.Bytes, unboxValue.Signed);
												}
												if (unboxValue.Bytes != 8)
												{
													return CsType.Single;
												}
												return CsType.Double;
											}
											return CsType.Int32;
										}
										TypeRef typeRef = TypeOf(ctx, arrayElem.Array).Ref;
										if (typeRef != null)
										{
											TypeRef element = typeRef.Element;
											if (element != null)
											{
												return model.ToCs(element);
											}
										}
										return ElemOfSize(arrayElem.ElemBytes, arrayElem.IsFloat);
									}
									return newValue.Type;
								}
								return FieldType(ctx, staticFieldAccess.FieldIndex);
							}
							return FieldTypeOf(ctx, fa);
						}
						return model.ToCs(ctx.P.TypeTable.Get(newArray.ElementTypeIndex));
					}
					return model.ToCs(ctx.P.TypeTable.Get(newWithCtor.TypeIndex));
				}
				return model.ToCs(ctx.P.TypeTable.Get(newObject.TypeIndex));
			}
			return model.StringCs;
		}
		if (!ctx.Types.TryGetValue(varRef.Var, out CsType value))
		{
			return varRef.Var.Type;
		}
		return value;
	}

	private static CsType IntOfSize(int bytes, bool signed)
	{
		return bytes switch
		{
			1 => signed ? CsType.Int8 : CsType.UInt8, 
			2 => signed ? CsType.Int16 : CsType.UInt16, 
			4 => signed ? CsType.Int32 : CsType.UInt32, 
			_ => signed ? CsType.Int64 : CsType.UInt64, 
		};
	}

	private static CsType ElemOfSize(int bytes, bool isFloat)
	{
		if (!isFloat)
		{
			return IntOfSize(bytes, signed: true);
		}
		if (bytes != 8)
		{
			return CsType.Single;
		}
		return CsType.Double;
	}

	private static CsType FieldType(LoweringContext ctx, int fieldIndex)
	{
		if (fieldIndex < 0 || fieldIndex >= ctx.P.Meta.Fields.Length)
		{
			return CsType.Unknown;
		}
		return ctx.Model.ToCs(ctx.P.TypeTable.Get(ctx.P.Meta.Fields[fieldIndex].TypeIndex));
	}

	internal static TypeRef[] ReceiverClassArgs(LoweringContext ctx, Expr receiver, int declaringTypeDef)
	{
		TypeRef typeRef = TypeOf(ctx, receiver).Ref;
		int num = 0;
		while (typeRef != null && typeRef.TypeDef >= 0 && num < 16)
		{
			if (typeRef.TypeDef == declaringTypeDef)
			{
				return typeRef.Args;
			}
			int parentIndex = ctx.P.Meta.Types[typeRef.TypeDef].ParentIndex;
			if (parentIndex < 0)
			{
				break;
			}
			typeRef = ctx.Model.Subst(ctx.P.TypeTable.Get(parentIndex), typeRef.Args, Array.Empty<TypeRef>());
			num++;
		}
		return Array.Empty<TypeRef>();
	}

	internal static MethodSig SigFor(LoweringContext ctx, int methodIndex, GenericMethodInfo? g, Expr? receiver)
	{
		MethodSig methodSig = ctx.Model.Sig(methodIndex, g);
		if ((object)receiver == null || methodSig.IsStatic)
		{
			return methodSig;
		}
		MethodSig methodSig2 = ctx.Model.Sig(methodIndex);
		if (!Il2CppModel.IsOpen(methodSig2.Return) && !methodSig2.Params.Any((ParamSig p) => Il2CppModel.IsOpen(p.Type)))
		{
			return methodSig;
		}
		if (g != null && !g.ClassArgs.All(delegate(TypeRef a)
		{
			byte code = a.Code;
			return (code == 14 || (uint)(code - 18) <= 2u || (uint)(code - 28) <= 2u) ? true : false;
		}))
		{
			return methodSig;
		}
		TypeRef[] array = ReceiverClassArgs(ctx, receiver, methodSig.DeclaringType);
		if (array.Length == 0)
		{
			return methodSig;
		}
		return ctx.Model.SigInstantiated(methodIndex, array, g?.MethodArgs);
	}

	private static CsType FieldTypeOf(LoweringContext ctx, FieldAccess fa)
	{
		if (fa.FieldIndex < 0 || fa.FieldIndex >= ctx.P.Meta.Fields.Length)
		{
			return CsType.Unknown;
		}
		TypeRef t = ctx.P.TypeTable.Get(ctx.P.Meta.Fields[fa.FieldIndex].TypeIndex);
		if (Il2CppModel.IsOpen(t))
		{
			TypeRef[] array = ReceiverClassArgs(ctx, fa.Object, ctx.P.Index.FieldOwner(fa.FieldIndex));
			if (array.Length != 0)
			{
				t = ctx.Model.Subst(t, array, Array.Empty<TypeRef>());
			}
		}
		return ctx.Model.ToCs(t);
	}

	private static CsType CallType(LoweringContext ctx, CallExpr ce)
	{
		GenericMethodInfo g = null;
		CallTarget target = ce.Target;
		int methodIndex;
		if (!(target is ManagedTarget managedTarget))
		{
			if (!(target is VirtualTarget virtualTarget))
			{
				return CsType.Unknown;
			}
			methodIndex = virtualTarget.MethodIndex;
		}
		else
		{
			methodIndex = managedTarget.MethodIndex;
			g = ((managedTarget.GenericIndex >= 0) ? ctx.Env.GenericOf(managedTarget.GenericIndex) : null);
		}
		MethodSig methodSig = SigFor(ctx, methodIndex, g, (ce.Args.Count > 0) ? ce.Args[0] : null);
		return ctx.Model.ToCs(methodSig.Return);
	}

	public static bool InferTypes(LoweringContext ctx)
	{
		bool flag = false;
		for (int i = 0; i < 8; i++)
		{
			bool flag2 = false;
			foreach (Block block in ctx.Fn.Blocks)
			{
				foreach (PhiNode phi in block.Phis)
				{
					CsType t = MergeTypes(ctx, phi.Inputs.Values.Select((Expr e) => TypeOf(ctx, e)));
					flag2 |= Set(ctx, phi.Dst, t);
				}
				foreach (Stmt stmt in block.Stmts)
				{
					if (stmt is Assign assign)
					{
						flag2 |= Set(ctx, assign.Dst, TypeOf(ctx, assign.Value));
					}
					if (stmt is Return { Value: VarRef value } && !ctx.IsNative)
					{
						flag2 |= Set(ctx, value.Var, ctx.Model.ToCs(ctx.Sig.Return));
					}
					foreach (Expr item in stmt.Operands())
					{
						flag2 |= LearnFromUses(ctx, item);
					}
				}
			}
			flag = flag || flag2;
			if (!flag2)
			{
				break;
			}
		}
		return flag;
	}

	public static bool InferFlagVars(LoweringContext ctx)
	{
		HashSet<Var> tested = new HashSet<Var>();
		foreach (Block block in ctx.Fn.Blocks)
		{
			foreach (Stmt stmt in block.Stmts)
			{
				foreach (Expr item in stmt.Operands())
				{
					Scan(item);
				}
			}
			foreach (PhiNode phi in block.Phis)
			{
				foreach (Expr value10 in phi.Inputs.Values)
				{
					Scan(value10);
				}
			}
		}
		tested.RemoveWhere((Var key) => ctx.Types.TryGetValue(key, out CsType value6) && value6.IsKnown && value6.Kind != CsKind.Int);
		if (tested.Count == 0)
		{
			return false;
		}
		Dictionary<Var, List<Expr>> dictionary = new Dictionary<Var, List<Expr>>();
		foreach (Block block2 in ctx.Fn.Blocks)
		{
			foreach (PhiNode phi2 in block2.Phis)
			{
				dictionary[phi2.Dst] = phi2.Inputs.Values.ToList();
			}
			foreach (Stmt stmt2 in block2.Stmts)
			{
				if (stmt2 is Assign assign && !assign.Dst.IsMutable)
				{
					dictionary[assign.Dst] = new List<Expr> { assign.Value };
				}
			}
		}
		bool flag = true;
		while (flag)
		{
			flag = false;
			foreach (Var item2 in tested.ToList())
			{
				if (!dictionary.TryGetValue(item2, out var value))
				{
					continue;
				}
				foreach (Expr item3 in value)
				{
					Var var = StripToVar(item3);
					if (var != null && (!ctx.Types.TryGetValue(var, out CsType value2) || !value2.IsKnown || value2.Kind == CsKind.Int) && tested.Add(var))
					{
						flag = true;
					}
				}
			}
			foreach (var (var3, list2) in dictionary)
			{
				if (tested.Contains(var3) || (ctx.Types.TryGetValue(var3, out CsType value3) && value3.IsKnown && value3.Kind != CsKind.Int))
				{
					continue;
				}
				bool flag2 = false;
				bool flag3 = true;
				foreach (Expr item4 in list2)
				{
					Expr expr = StripWidthConversions(item4);
					if ((!(expr is Undef) && (!(expr is Const { Value: var value4 }) || (ulong)value4 > 1uL)) || 1 == 0)
					{
						if (!(expr is VarRef varRef) || (!tested.Contains(varRef.Var) && varRef.Var != var3))
						{
							flag3 = false;
							break;
						}
						flag2 |= varRef.Var != var3;
					}
				}
				if (flag3 && flag2)
				{
					tested.Add(var3);
					flag = true;
				}
			}
		}
		bool flag4 = true;
		while (flag4)
		{
			flag4 = false;
			foreach (Var v in tested.ToList())
			{
				if (!(v.PhiDef?.Inputs.Values.All((Expr i) => i is Undef || (i is VarRef varRef2 && varRef2.Var == v) || IsFlagValue(i)) ?? (v.Def is Assign assign2 && IsFlagValue(assign2.Value))))
				{
					tested.Remove(v);
					flag4 = true;
				}
			}
		}
		bool result = false;
		foreach (Var item5 in tested)
		{
			if (!ctx.Types.TryGetValue(item5, out CsType value5) || value5.Kind != CsKind.Bool)
			{
				ctx.Types[item5] = CsType.Bool;
				result = true;
			}
		}
		return result;
		bool IsFlagValue(Expr e)
		{
			e = StripWidthConversions(e);
			if (e is Const { Value: var value6 })
			{
				if ((ulong)value6 <= 1uL)
				{
					return true;
				}
			}
			else
			{
				if (e is BoolConst || e is Cmp || e is BoolNot || e is BoolAnd || e is BoolOr)
				{
					return true;
				}
				if (e is Select obj3)
				{
					if (obj3.IfTrue is Const { Value: var value7 } && (ulong)value7 <= 1uL && obj3.IfFalse is Const { Value: var value8 } && (ulong)value8 <= 1uL)
					{
						return true;
					}
				}
				else if (e is VarRef varRef2)
				{
					CsType value9;
					return tested.Contains(varRef2.Var) || (ctx.Types.TryGetValue(varRef2.Var, out value9) && value9.Kind == CsKind.Bool);
				}
			}
			return false;
		}
		void Scan(Expr e)
		{
			ExprUtil.Visit(e, delegate(Expr n)
			{
				if (n is Bin { Op: BinOp.And, B: Const b } bin && b.Value == 1)
				{
					Expr a = bin.A;
					Var var4 = StripToVar(a);
					if (var4 != null)
					{
						tested.Add(var4);
					}
				}
			});
		}
	}

	private static Var? StripToVar(Expr e)
	{
		if (!(StripWidthConversions(e) is VarRef varRef))
		{
			return null;
		}
		return varRef.Var;
	}

	private static Expr StripWidthConversions(Expr e)
	{
		while (true)
		{
			if (e is Trunc trunc)
			{
				e = trunc.A;
				continue;
			}
			if (!(e is Ext ext))
			{
				break;
			}
			e = ext.A;
		}
		return e;
	}

	private static bool Set(LoweringContext ctx, Var v, CsType t)
	{
		if (!t.IsKnown)
		{
			return false;
		}
		if (ctx.Types.TryGetValue(v, out CsType value) && value.IsKnown)
		{
			if (value.Kind == CsKind.Ref && t.Kind == CsKind.Ref && value.Name == "object" && t.Name != "object")
			{
				ctx.Types[v] = t;
				return true;
			}
			bool flag = value.Kind == CsKind.Int && value.Ref == null;
			if (flag)
			{
				CsKind kind = t.Kind;
				bool flag2 = ((kind == CsKind.Bool || kind - 4 <= CsKind.Int) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				ctx.Types[v] = t;
				return true;
			}
			return false;
		}
		ctx.Types[v] = t;
		return true;
	}

	private static CsType MergeTypes(LoweringContext ctx, IEnumerable<CsType> types)
	{
		CsType csType = null;
		foreach (CsType type in types)
		{
			if (!type.IsKnown)
			{
				continue;
			}
			if ((object)csType == null)
			{
				csType = type;
			}
			else
			{
				if (csType == type || csType.Kind != CsKind.Ref || type.Kind != CsKind.Ref)
				{
					continue;
				}
				int typeDef = csType.TypeDef;
				int b = type.TypeDef;
				if (typeDef >= 0 && b >= 0 && csType.Ref.Code == 18 && type.Ref.Code == 18)
				{
					int num = ctx.Model.Ancestors(typeDef).FirstOrDefault((int x) => ctx.Model.Ancestors(b).Contains(x), -1);
					csType = ((num >= 0) ? ctx.Model.ClassType(num) : CsType.Object);
				}
				else
				{
					csType = CsType.Object;
				}
			}
		}
		return csType ?? CsType.Unknown;
	}

	private static bool LearnFromUses(LoweringContext ctx, Expr e)
	{
		bool changed = false;
		ExprUtil.Visit(e, delegate(Expr n)
		{
			if (n is CallExpr callExpr)
			{
				if (callExpr.Target is ManagedTarget managedTarget)
				{
					GenericMethodInfo generic = ((managedTarget.GenericIndex >= 0) ? ctx.Env.GenericOf(managedTarget.GenericIndex) : null);
					MethodSig methodSig = ctx.Model.Sig(managedTarget.MethodIndex, generic);
					int num = 0;
					if (!methodSig.IsStatic && callExpr.Args.Count > 0)
					{
						if (callExpr.Args[0] is VarRef varRef && !TypeKnown(ctx, varRef.Var))
						{
							changed |= Set(ctx, varRef.Var, ctx.Model.ClassType(methodSig.DeclaringType));
						}
						num = 1;
					}
					ParamSig[] array = methodSig.Params;
					foreach (ParamSig paramSig in array)
					{
						if (num < callExpr.Args.Count && callExpr.Args[num] is VarRef varRef2 && !TypeKnown(ctx, varRef2.Var) && !paramSig.ByRef)
						{
							CsType csType = ctx.Model.ToCs(paramSig.Type);
							CsKind kind = csType.Kind;
							if ((kind == CsKind.Bool || kind - 4 <= CsKind.Bool) ? true : false)
							{
								changed |= Set(ctx, varRef2.Var, csType);
							}
						}
						num++;
					}
				}
			}
			else if (n is ArrayElem arrayElem)
			{
				Expr index = arrayElem.Index;
				if (StripAdd(index) is VarRef varRef3 && !TypeKnown(ctx, varRef3.Var))
				{
					changed |= Set(ctx, varRef3.Var, CsType.Int32);
				}
			}
			else if (n is FieldAccess { Object: VarRef varRef4 } fieldAccess && !TypeKnown(ctx, varRef4.Var))
			{
				int num2 = ctx.P.Index.FieldOwner(fieldAccess.FieldIndex);
				if (num2 >= 0)
				{
					changed |= Set(ctx, varRef4.Var, ctx.Model.ClassType(num2));
				}
			}
		});
		return changed;
	}

	private static Expr StripAdd(Expr e)
	{
		while (true)
		{
			Bin bin = e as Bin;
			bool flag;
			if ((object)bin != null)
			{
				BinOp op = bin.Op;
				if (op <= BinOp.Sub && bin.B is Const)
				{
					flag = true;
					goto IL_0028;
				}
			}
			flag = false;
			goto IL_0028;
			IL_0028:
			if (flag)
			{
				e = bin.A;
				continue;
			}
			if (e is Ext ext)
			{
				e = ext.A;
				continue;
			}
			if (!(e is Trunc trunc))
			{
				break;
			}
			e = trunc.A;
		}
		return e;
	}

	private static bool TypeKnown(LoweringContext ctx, Var v)
	{
		if (ctx.Types.TryGetValue(v, out CsType value))
		{
			return value.IsKnown;
		}
		return false;
	}

	public static void Run(LoweringContext ctx)
	{
		IrFunction fn = ctx.Fn;
		SetupParameters(ctx);
		for (int i = 0; i < 3; i++)
		{
			bool num = SplitLoadPhis(ctx) | FoldConstantLoads(ctx);
			new Optimizer(fn).Run();
			bool num2 = num | RemoveGuards(ctx) | CfgEdit.Simplify(fn) | CfgEdit.BypassEmptyBlocks(fn);
			new Optimizer(fn).Run();
			if (!num2)
			{
				break;
			}
		}
		if (ResolveInterfaceDispatch(ctx))
		{
			new Optimizer(fn).Run();
			CfgEdit.Simplify(fn);
		}
		if (NormalizeInductionVars(ctx))
		{
			new Optimizer(fn).Run();
		}
		LowerReturns(ctx);
		ResolveDirectCalls(ctx);
		new Optimizer(fn).Run();
		if (RemoveRedundantTests(ctx))
		{
			new Optimizer(fn).Run();
			CfgEdit.Simplify(fn);
		}
		PromoteStackObjects(ctx);
		new Optimizer(fn).Run();
		ForwardStackStores(ctx);
		if (DemoteStackSlots(ctx, substituteOnly: true))
		{
			new Optimizer(fn).Run();
		}
		new Optimizer(fn).Run();
		for (int j = 0; j < 6; j++)
		{
			bool num3 = InferTypes(ctx) | RecognizeCasts(ctx) | ExpandPackedStores(ctx) | SplitWideConstantStores(ctx) | LowerMemory(ctx) | LowerBlockCopies(ctx) | CollapseStructStores(ctx) | ResolveVirtualCalls(ctx) | MergeConstructors(ctx) | PromoteStackObjects(ctx);
			new Optimizer(fn).Run();
			if (!num3)
			{
				break;
			}
		}
		for (int k = 0; k < 3; k++)
		{
			if (!(InferTypes(ctx) | ExpandPackedStores(ctx) | LowerMemory(ctx) | LowerBlockCopies(ctx) | CollapseStructStores(ctx) | PromoteStackObjects(ctx)))
			{
				break;
			}
			new Optimizer(fn).Run();
		}
		RemoveDeadLocalStores(ctx);
		FinishIndirectCalls(ctx);
		new Optimizer(fn).Run();
		CfgEdit.Simplify(fn);
		new Optimizer(fn).Run();
		DemoteStackSlots(ctx);
		new Optimizer(fn).Run();
		InferTypes(ctx);
		InferFlagVars(ctx);
	}
}
