using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CppSpy.Core.Decompiler;

public static class IrPrinter
{
	public static string Print(IrFunction fn)
	{
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(11, 1, stringBuilder2);
		handler.AppendLiteral("function 0x");
		handler.AppendFormatted(fn.Addr, "X");
		stringBuilder3.AppendLine(ref handler);
		foreach (Block block in fn.Blocks)
		{
			stringBuilder2 = stringBuilder;
			StringBuilder stringBuilder4 = stringBuilder2;
			handler = new StringBuilder.AppendInterpolatedStringHandler(5, 2, stringBuilder2);
			handler.AppendLiteral("B");
			handler.AppendFormatted(block.Index);
			handler.AppendLiteral(" @0x");
			handler.AppendFormatted(block.Addr, "X");
			stringBuilder4.Append(ref handler);
			if (block.Preds.Count > 0)
			{
				stringBuilder.Append("  <- " + string.Join(", ", block.Preds.Select((Block p) => "B" + p.Index)));
			}
			stringBuilder.AppendLine();
			foreach (PhiNode phi in block.Phis)
			{
				stringBuilder2 = stringBuilder;
				StringBuilder stringBuilder5 = stringBuilder2;
				handler = new StringBuilder.AppendInterpolatedStringHandler(12, 2, stringBuilder2);
				handler.AppendLiteral("    ");
				handler.AppendFormatted(Name(phi.Dst));
				handler.AppendLiteral(" = phi(");
				handler.AppendFormatted(string.Join(", ", phi.Inputs.Select<KeyValuePair<Block, Expr>, string>((KeyValuePair<Block, Expr> i) => $"B{i.Key.Index}: {Expr(i.Value)}")));
				handler.AppendLiteral(")");
				stringBuilder5.AppendLine(ref handler);
			}
			foreach (Stmt stmt in block.Stmts)
			{
				stringBuilder.AppendLine("    " + Stmt(stmt));
			}
		}
		return stringBuilder.ToString();
	}

	public static string Name(Var v)
	{
		return v.Name ?? v.ToString();
	}

	public static string Stmt(Stmt s)
	{
		if (!(s is Assign assign))
		{
			if (!(s is StoreStmt storeStmt))
			{
				if (!(s is CallStmt callStmt))
				{
					if (!(s is Jump jump))
					{
						if (!(s is CondJump condJump))
						{
							if (!(s is SwitchJump switchJump))
							{
								if (!(s is Return obj))
								{
									if (!(s is IndirectJump indirectJump))
									{
										if (!(s is Unreachable unreachable))
										{
											if (!(s is AsmStmt asmStmt))
											{
												if (!(s is ExprStmt exprStmt))
												{
													if (s is ThrowStmt throwStmt)
													{
														return "throw " + Expr(throwStmt.Exception);
													}
													return s.GetType().Name;
												}
												return Expr(exprStmt.Value);
											}
											return "asm \"" + asmStmt.Text + "\"";
										}
										return "unreachable" + ((unreachable.Reason == null) ? "" : (" // " + unreachable.Reason));
									}
									return "jump *" + Expr(indirectJump.Target);
								}
								return "return " + (((object)obj.Value == null) ? string.Join(", ", obj.RegValues.Select(Expr)) : Expr(obj.Value));
							}
							return $"switch ({Expr(switchJump.Value)}) [{string.Join(", ", switchJump.Cases.Select((Block c) => "B" + c.Index))}] default B{switchJump.Default.Index}";
						}
						return $"if ({Expr(condJump.Cond)}) goto B{condJump.IfTrue.Index} else B{condJump.IfFalse.Index}";
					}
					return $"goto B{jump.Target.Index}";
				}
				return $"{((callStmt.Outputs.Count > 0) ? ("(" + string.Join(", ", callStmt.Outputs.Select(Name)) + ") = ") : "")}{(callStmt.IsTailCall ? "tailcall " : "call ")}{Target(callStmt.Target)}({string.Join(", ", (callStmt.Resolved ? callStmt.Args : callStmt.RegArgs).Select(Expr))}){(callStmt.NoReturn ? "  [noreturn]" : "")}";
			}
			return $"*({(storeStmt.IsFloat ? "f" : "u")}{storeStmt.Bytes * 8}*)({Expr(storeStmt.Address)}) = {Expr(storeStmt.Value)}";
		}
		return Name(assign.Dst) + " = " + Expr(assign.Value);
	}

	public static string Target(CallTarget t)
	{
		if (!(t is DirectTarget directTarget))
		{
			if (!(t is ManagedTarget managedTarget))
			{
				if (!(t is VirtualTarget virtualTarget))
				{
					if (!(t is IndirectTarget indirectTarget))
					{
						if (t is NativeTarget nativeTarget)
						{
							return nativeTarget.Name;
						}
						return "?";
					}
					return "*" + Expr(indirectTarget.Address);
				}
				return $"vcall#{virtualTarget.MethodIndex}";
			}
			return $"method#{managedTarget.MethodIndex}";
		}
		return $"sub_{directTarget.Address:X}";
	}

	public static string Expr(Expr e)
	{
		if (!(e is Const { Width: var width } obj))
		{
			if (!(e is FConst { Value: var value } fConst))
			{
				if (!(e is VarRef varRef))
				{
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
												if (!(e is Load load))
												{
													if (!(e is FlagsSub flagsSub))
													{
														if (!(e is FlagsAdd flagsAdd))
														{
															if (!(e is FlagsTest flagsTest))
															{
																if (!(e is FlagsFloat flagsFloat))
																{
																	if (!(e is FlagsConst flagsConst))
																	{
																		if (!(e is FlagsSelect flagsSelect))
																		{
																			if (!(e is CcOf { Cc: var cc } ccOf))
																			{
																				if (!(e is Cmp cmp))
																				{
																					if (!(e is BoolAnd boolAnd))
																					{
																						if (!(e is BoolOr boolOr))
																						{
																							if (!(e is BoolNot boolNot))
																							{
																								if (!(e is BoolConst boolConst))
																								{
																									if (!(e is Select obj2))
																									{
																										if (!(e is StackAddr stackAddr))
																										{
																											if (!(e is Intrinsic intrinsic))
																											{
																												if (!(e is Pack pack))
																												{
																													if (!(e is Lane lane))
																													{
																														if (!(e is ClassOf classOf))
																														{
																															if (!(e is TypeObjOf typeObjOf))
																															{
																																if (!(e is StringLit stringLit))
																																{
																																	if (!(e is MethodInfoOf methodInfoOf))
																																	{
																																		if (!(e is MethodSpecOf methodSpecOf))
																																		{
																																			if (!(e is FieldInfoOf fieldInfoOf))
																																			{
																																				if (!(e is NullConst))
																																				{
																																					if (!(e is FieldAccess fieldAccess))
																																					{
																																						if (!(e is StaticFieldAccess staticFieldAccess))
																																						{
																																							if (!(e is ArrayElem arrayElem))
																																							{
																																								if (!(e is ArrayLength arrayLength))
																																								{
																																									if (!(e is StringLength stringLength))
																																									{
																																										if (!(e is StringChar stringChar))
																																										{
																																											if (!(e is NewObject newObject))
																																											{
																																												if (!(e is NewArray newArray))
																																												{
																																													if (!(e is IsInstOf isInstOf))
																																													{
																																														if (!(e is BoxOf boxOf))
																																														{
																																															if (!(e is UnboxOf unboxOf))
																																															{
																																																if (!(e is CallExpr callExpr))
																																																{
																																																	if (!(e is AddrOf addrOf))
																																																	{
																																																		if (!(e is NewValue newValue))
																																																		{
																																																			if (!(e is DefaultOf defaultOf))
																																																			{
																																																				if (!(e is NewWithCtor newWithCtor))
																																																				{
																																																					if (!(e is MakeStruct makeStruct))
																																																					{
																																																						if (!(e is StructPart structPart))
																																																						{
																																																							if (!(e is InterfaceInvokeData interfaceInvokeData))
																																																							{
																																																								if (!(e is VirtualInvokeData virtualInvokeData))
																																																								{
																																																									if (!(e is StaticBase staticBase))
																																																									{
																																																										if (e is BoxedData boxedData)
																																																										{
																																																											return "&boxed(" + Expr(boxedData.Obj) + ")";
																																																										}
																																																										return e.GetType().Name;
																																																									}
																																																									return $"statics#{staticBase.TypeIndex}";
																																																								}
																																																								return $"vdata[+0x{virtualInvokeData.VtableOffset:X}]({Expr(virtualInvokeData.Obj)})";
																																																							}
																																																							return $"ifacedata#{interfaceInvokeData.InterfaceType}.slot{interfaceInvokeData.Slot}({Expr(interfaceInvokeData.Obj)})";
																																																						}
																																																						return $"{Expr(structPart.Struct)}.part{structPart.Index}";
																																																					}
																																																					return $"struct {makeStruct.Type.Name}({string.Join(", ", makeStruct.Parts.Select(Expr))})";
																																																				}
																																																				return $"new#{newWithCtor.TypeIndex}.ctor#{newWithCtor.MethodIndex}({string.Join(", ", newWithCtor.Args.Select(Expr))})";
																																																			}
																																																			return "default(" + defaultOf.Type.Name + ")";
																																																		}
																																																		return $"new {newValue.Type.Name}.ctor#{newValue.MethodIndex}({string.Join(", ", newValue.Args.Select(Expr))})";
																																																	}
																																																	return "&" + Expr(addrOf.Inner);
																																																}
																																																return Target(callExpr.Target) + "(" + string.Join(", ", callExpr.Args.Select(Expr)) + ")";
																																															}
																																															return $"unbox#{unboxOf.TypeIndex}({Expr(unboxOf.Obj)})";
																																														}
																																														return $"box#{boxOf.TypeIndex}({Expr(boxOf.Value)})";
																																													}
																																													return $"{(isInstOf.Throwing ? "cast" : "isinst")}#{isInstOf.TypeIndex}({Expr(isInstOf.Obj)})";
																																												}
																																												return $"newarray#{newArray.ElementTypeIndex}({Expr(newArray.Length)})";
																																											}
																																											return $"new#{newObject.TypeIndex}";
																																										}
																																										return Expr(stringChar.Str) + "[" + Expr(stringChar.Index) + "]";
																																									}
																																									return Expr(stringLength.Str) + ".Length";
																																								}
																																								return Expr(arrayLength.Array) + ".Length";
																																							}
																																							return Expr(arrayElem.Array) + "[" + Expr(arrayElem.Index) + "]";
																																						}
																																						return $"static.field#{staticFieldAccess.FieldIndex}";
																																					}
																																					return $"{Expr(fieldAccess.Object)}.field#{fieldAccess.FieldIndex}";
																																				}
																																				return "null";
																																			}
																																			return $"fieldinfo#{fieldInfoOf.FieldIndex}";
																																		}
																																		return $"methodspec#{methodSpecOf.SpecIndex}";
																																	}
																																	return $"methodinfo#{methodInfoOf.MethodIndex}";
																																}
																																return "\"" + stringLit.Value.Replace("\n", "\\n") + "\"";
																															}
																															return $"typeof#{typeObjOf.TypeIndex}";
																														}
																														return $"class#{classOf.TypeIndex}";
																													}
																													return $"{Expr(lane.Vec)}.lane{lane.Index}";
																												}
																												return "pack(" + string.Join(", ", pack.Lanes.Select(Expr)) + ")";
																											}
																											return intrinsic.Name + "(" + string.Join(", ", intrinsic.Args.Select(Expr)) + ")";
																										}
																										return (stackAddr.Offset >= 0) ? $"&stack[+0x{stackAddr.Offset:X}]" : $"&stack[-0x{-stackAddr.Offset:X}]";
																									}
																									return $"({Expr(obj2.Cond)} ? {Expr(obj2.IfTrue)} : {Expr(obj2.IfFalse)})";
																								}
																								return boolConst.Value ? "true" : "false";
																							}
																							return "!" + Expr(boolNot.A);
																						}
																						return $"({Expr(boolOr.A)} || {Expr(boolOr.B)})";
																					}
																					return $"({Expr(boolAnd.A)} && {Expr(boolAnd.B)})";
																				}
																				return $"({Expr(cmp.A)} {CcText(cmp.Cc)}{(cmp.IsFloat ? "f" : "")} {Expr(cmp.B)})";
																			}
																			return cc.ToString().ToLowerInvariant() + "?(" + Expr(ccOf.Flags) + ")";
																		}
																		return $"flags.sel({Expr(flagsSelect.Cond)} ? {Expr(flagsSelect.IfTrue)} : {Expr(flagsSelect.IfFalse)})";
																	}
																	return $"flags#{flagsConst.Nzcv:X}";
																}
																return $"flags.fcmp({Expr(flagsFloat.A)}, {Expr(flagsFloat.B)})";
															}
															return $"flags.test{flagsTest.Width}({Expr(flagsTest.A)}, {Expr(flagsTest.B)})";
														}
														return $"flags.add{flagsAdd.Width}({Expr(flagsAdd.A)}, {Expr(flagsAdd.B)})";
													}
													return $"flags.sub{flagsSub.Width}({Expr(flagsSub.A)}, {Expr(flagsSub.B)})";
												}
												return $"*({(load.IsFloat ? "f" : (load.Signed ? "s" : "u"))}{load.Bytes * 8}*)({Expr(load.Addr)})";
											}
											return $"cvt.{cvt.Kind}{cvt.FromBits}->{cvt.ToBits}({Expr(cvt.A)})";
										}
										return $"f{fUn.Op}({Expr(fUn.A)})";
									}
									return $"({Expr(fBin.A)} f{fBin.Op} {Expr(fBin.B)})";
								}
								return $"{(ext.Signed ? "sext" : "zext")}{ext.FromBits}({Expr(ext.A)})";
							}
							return $"trunc{trunc.Width}({Expr(trunc.A)})";
						}
						return $"{un.Op}{((un.Width == 64) ? "" : un.Width.ToString())}({Expr(un.A)})";
					}
					return $"({Expr(bin.A)} {OpText(bin.Op)}{((bin.Width == 64) ? "" : bin.Width.ToString())} {Expr(bin.B)})";
				}
				return Name(varRef.Var);
			}
			return value.ToString("R", CultureInfo.InvariantCulture) + (fConst.IsDouble ? "d" : "f");
		}
		string result;
		if (width == 8 || width == 16 || width == 32)
		{
			result = $"0x{obj.Value:X}:{obj.Width}";
		}
		else
		{
			long value2 = obj.Value;
			result = ((value2 >= -4096 && value2 <= 4096) ? obj.Value.ToString(CultureInfo.InvariantCulture) : $"0x{obj.Value:X}");
		}
		return result;
	}

	private static string OpText(BinOp op)
	{
		return op switch
		{
			BinOp.Add => "+", 
			BinOp.Sub => "-", 
			BinOp.Mul => "*", 
			BinOp.SDiv => "/s", 
			BinOp.UDiv => "/u", 
			BinOp.And => "&", 
			BinOp.Or => "|", 
			BinOp.Xor => "^", 
			BinOp.Shl => "<<", 
			BinOp.LShr => ">>u", 
			BinOp.AShr => ">>s", 
			BinOp.Ror => "ror", 
			BinOp.SMulH => "smulh", 
			BinOp.UMulH => "umulh", 
			_ => op.ToString(), 
		};
	}

	private static string CcText(Cc cc)
	{
		return cc switch
		{
			Cc.Eq => "==", 
			Cc.Ne => "!=", 
			Cc.Hs => ">=u", 
			Cc.Lo => "<u", 
			Cc.Hi => ">u", 
			Cc.Ls => "<=u", 
			Cc.Ge => ">=", 
			Cc.Lt => "<", 
			Cc.Gt => ">", 
			Cc.Le => "<=", 
			Cc.Mi => "<0", 
			Cc.Pl => ">=0", 
			Cc.Vs => "vs", 
			Cc.Vc => "vc", 
			_ => cc.ToString(), 
		};
	}
}
