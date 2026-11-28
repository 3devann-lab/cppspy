using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Decompiler;

public static class ExprUtil
{
	public static Expr Map(Expr e, Func<Expr, Expr> f)
	{
		Expr expr = ((e is Bin bin) ? bin with
		{
			A = Map(bin.A, f),
			B = Map(bin.B, f)
		} : ((e is Un un) ? un with
		{
			A = Map(un.A, f)
		} : ((e is Trunc trunc) ? trunc with
		{
			A = Map(trunc.A, f)
		} : ((e is Ext ext) ? ext with
		{
			A = Map(ext.A, f)
		} : ((e is FBin fBin) ? fBin with
		{
			A = Map(fBin.A, f),
			B = Map(fBin.B, f)
		} : ((e is FUn fUn) ? fUn with
		{
			A = Map(fUn.A, f)
		} : ((e is Cvt cvt) ? cvt with
		{
			A = Map(cvt.A, f)
		} : ((e is Load load) ? load with
		{
			Addr = Map(load.Addr, f)
		} : ((e is FlagsSub flagsSub) ? flagsSub with
		{
			A = Map(flagsSub.A, f),
			B = Map(flagsSub.B, f)
		} : ((e is FlagsAdd flagsAdd) ? flagsAdd with
		{
			A = Map(flagsAdd.A, f),
			B = Map(flagsAdd.B, f)
		} : ((e is FlagsTest flagsTest) ? flagsTest with
		{
			A = Map(flagsTest.A, f),
			B = Map(flagsTest.B, f)
		} : ((e is FlagsFloat flagsFloat) ? flagsFloat with
		{
			A = Map(flagsFloat.A, f),
			B = Map(flagsFloat.B, f)
		} : ((e is FlagsSelect flagsSelect) ? flagsSelect with
		{
			Cond = Map(flagsSelect.Cond, f),
			IfTrue = Map(flagsSelect.IfTrue, f),
			IfFalse = Map(flagsSelect.IfFalse, f)
		} : ((e is CcOf ccOf) ? ccOf with
		{
			Flags = Map(ccOf.Flags, f)
		} : ((e is Cmp cmp) ? cmp with
		{
			A = Map(cmp.A, f),
			B = Map(cmp.B, f)
		} : ((e is BoolAnd boolAnd) ? boolAnd with
		{
			A = Map(boolAnd.A, f),
			B = Map(boolAnd.B, f)
		} : ((e is BoolOr boolOr) ? boolOr with
		{
			A = Map(boolOr.A, f),
			B = Map(boolOr.B, f)
		} : ((e is BoolNot boolNot) ? boolNot with
		{
			A = Map(boolNot.A, f)
		} : ((e is Select obj) ? obj with
		{
			Cond = Map(obj.Cond, f),
			IfTrue = Map(obj.IfTrue, f),
			IfFalse = Map(obj.IfFalse, f)
		} : ((e is Intrinsic intrinsic) ? intrinsic with
		{
			Args = intrinsic.Args.Select((Expr a) => Map(a, f)).ToList()
		} : ((e is Pack pack) ? pack with
		{
			Lanes = pack.Lanes.Select((Expr a) => Map(a, f)).ToList()
		} : ((e is Lane lane) ? lane with
		{
			Vec = Map(lane.Vec, f)
		} : ((e is FieldAccess fieldAccess) ? fieldAccess with
		{
			Object = Map(fieldAccess.Object, f)
		} : ((e is ArrayElem arrayElem) ? arrayElem with
		{
			Array = Map(arrayElem.Array, f),
			Index = Map(arrayElem.Index, f)
		} : ((e is ArrayLength arrayLength) ? arrayLength with
		{
			Array = Map(arrayLength.Array, f)
		} : ((e is StringLength stringLength) ? stringLength with
		{
			Str = Map(stringLength.Str, f)
		} : ((e is StringChar stringChar) ? stringChar with
		{
			Str = Map(stringChar.Str, f),
			Index = Map(stringChar.Index, f)
		} : ((e is NewArray newArray) ? newArray with
		{
			Length = Map(newArray.Length, f)
		} : ((e is IsInstOf isInstOf) ? isInstOf with
		{
			Obj = Map(isInstOf.Obj, f)
		} : ((e is BoxOf boxOf) ? boxOf with
		{
			Value = Map(boxOf.Value, f)
		} : ((e is UnboxOf unboxOf) ? unboxOf with
		{
			Obj = Map(unboxOf.Obj, f)
		} : ((e is NewWithCtor newWithCtor) ? newWithCtor with
		{
			Args = newWithCtor.Args.Select((Expr a) => Map(a, f)).ToList()
		} : ((e is NewValue newValue) ? newValue with
		{
			Args = newValue.Args.Select((Expr a) => Map(a, f)).ToList()
		} : ((e is AddrOf addrOf) ? addrOf with
		{
			Inner = Map(addrOf.Inner, f)
		} : ((e is MakeStruct makeStruct) ? makeStruct with
		{
			Parts = makeStruct.Parts.Select((Expr a) => Map(a, f)).ToList()
		} : ((e is StructPart structPart) ? structPart with
		{
			Struct = Map(structPart.Struct, f)
		} : ((e is InterfaceInvokeData interfaceInvokeData) ? interfaceInvokeData with
		{
			Obj = Map(interfaceInvokeData.Obj, f)
		} : ((e is VirtualInvokeData virtualInvokeData) ? virtualInvokeData with
		{
			Obj = Map(virtualInvokeData.Obj, f)
		} : ((e is BoxedData boxedData) ? boxedData with
		{
			Obj = Map(boxedData.Obj, f)
		} : ((e is UnboxValue unboxValue) ? unboxValue with
		{
			Obj = Map(unboxValue.Obj, f)
		} : ((!(e is CallExpr callExpr)) ? e : callExpr with
		{
			Target = ((callExpr.Target is IndirectTarget indirectTarget) ? indirectTarget with
			{
				Address = Map(indirectTarget.Address, f)
			} : callExpr.Target),
			Args = callExpr.Args.Select((Expr a) => Map(a, f)).ToList()
		})))))))))))))))))))))))))))))))))))))))));
		Expr arg = expr;
		return f(arg);
	}

	public static void Visit(Expr e, Action<Expr> f)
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
														if (!(e is FlagsSelect flagsSelect))
														{
															if (!(e is CcOf ccOf))
															{
																if (!(e is Cmp cmp))
																{
																	if (!(e is BoolAnd boolAnd))
																	{
																		if (!(e is BoolOr boolOr))
																		{
																			if (!(e is BoolNot boolNot))
																			{
																				if (!(e is Select obj))
																				{
																					if (!(e is Intrinsic intrinsic))
																					{
																						if (!(e is Pack pack))
																						{
																							if (!(e is Lane lane))
																							{
																								if (!(e is FieldAccess fieldAccess))
																								{
																									if (!(e is ArrayElem arrayElem))
																									{
																										if (!(e is ArrayLength arrayLength))
																										{
																											if (!(e is StringLength stringLength))
																											{
																												if (!(e is StringChar stringChar))
																												{
																													if (!(e is NewArray newArray))
																													{
																														if (!(e is IsInstOf isInstOf))
																														{
																															if (!(e is BoxOf boxOf))
																															{
																																if (!(e is UnboxOf unboxOf))
																																{
																																	if (!(e is NewWithCtor newWithCtor))
																																	{
																																		if (!(e is NewValue newValue))
																																		{
																																			if (!(e is AddrOf addrOf))
																																			{
																																				if (!(e is MakeStruct makeStruct))
																																				{
																																					if (!(e is StructPart structPart))
																																					{
																																						if (!(e is InterfaceInvokeData interfaceInvokeData))
																																						{
																																							if (!(e is VirtualInvokeData virtualInvokeData))
																																							{
																																								if (!(e is BoxedData boxedData))
																																								{
																																									if (!(e is UnboxValue unboxValue))
																																									{
																																										if (e is CallExpr callExpr)
																																										{
																																											if (callExpr.Target is IndirectTarget indirectTarget)
																																											{
																																												Visit(indirectTarget.Address, f);
																																											}
																																											foreach (Expr arg in callExpr.Args)
																																											{
																																												Visit(arg, f);
																																											}
																																										}
																																									}
																																									else
																																									{
																																										Visit(unboxValue.Obj, f);
																																									}
																																								}
																																								else
																																								{
																																									Visit(boxedData.Obj, f);
																																								}
																																							}
																																							else
																																							{
																																								Visit(virtualInvokeData.Obj, f);
																																							}
																																						}
																																						else
																																						{
																																							Visit(interfaceInvokeData.Obj, f);
																																						}
																																					}
																																					else
																																					{
																																						Visit(structPart.Struct, f);
																																					}
																																				}
																																				else
																																				{
																																					foreach (Expr part in makeStruct.Parts)
																																					{
																																						Visit(part, f);
																																					}
																																				}
																																			}
																																			else
																																			{
																																				Visit(addrOf.Inner, f);
																																			}
																																		}
																																		else
																																		{
																																			foreach (Expr arg2 in newValue.Args)
																																			{
																																				Visit(arg2, f);
																																			}
																																		}
																																	}
																																	else
																																	{
																																		foreach (Expr arg3 in newWithCtor.Args)
																																		{
																																			Visit(arg3, f);
																																		}
																																	}
																																}
																																else
																																{
																																	Visit(unboxOf.Obj, f);
																																}
																															}
																															else
																															{
																																Visit(boxOf.Value, f);
																															}
																														}
																														else
																														{
																															Visit(isInstOf.Obj, f);
																														}
																													}
																													else
																													{
																														Visit(newArray.Length, f);
																													}
																												}
																												else
																												{
																													Visit(stringChar.Str, f);
																													Visit(stringChar.Index, f);
																												}
																											}
																											else
																											{
																												Visit(stringLength.Str, f);
																											}
																										}
																										else
																										{
																											Visit(arrayLength.Array, f);
																										}
																									}
																									else
																									{
																										Visit(arrayElem.Array, f);
																										Visit(arrayElem.Index, f);
																									}
																								}
																								else
																								{
																									Visit(fieldAccess.Object, f);
																								}
																							}
																							else
																							{
																								Visit(lane.Vec, f);
																							}
																						}
																						else
																						{
																							foreach (Expr lane2 in pack.Lanes)
																							{
																								Visit(lane2, f);
																							}
																						}
																					}
																					else
																					{
																						foreach (Expr arg4 in intrinsic.Args)
																						{
																							Visit(arg4, f);
																						}
																					}
																				}
																				else
																				{
																					Visit(obj.Cond, f);
																					Visit(obj.IfTrue, f);
																					Visit(obj.IfFalse, f);
																				}
																			}
																			else
																			{
																				Visit(boolNot.A, f);
																			}
																		}
																		else
																		{
																			Visit(boolOr.A, f);
																			Visit(boolOr.B, f);
																		}
																	}
																	else
																	{
																		Visit(boolAnd.A, f);
																		Visit(boolAnd.B, f);
																	}
																}
																else
																{
																	Visit(cmp.A, f);
																	Visit(cmp.B, f);
																}
															}
															else
															{
																Visit(ccOf.Flags, f);
															}
														}
														else
														{
															Visit(flagsSelect.Cond, f);
															Visit(flagsSelect.IfTrue, f);
															Visit(flagsSelect.IfFalse, f);
														}
													}
													else
													{
														Visit(flagsFloat.A, f);
														Visit(flagsFloat.B, f);
													}
												}
												else
												{
													Visit(flagsTest.A, f);
													Visit(flagsTest.B, f);
												}
											}
											else
											{
												Visit(flagsAdd.A, f);
												Visit(flagsAdd.B, f);
											}
										}
										else
										{
											Visit(flagsSub.A, f);
											Visit(flagsSub.B, f);
										}
									}
									else
									{
										Visit(load.Addr, f);
									}
								}
								else
								{
									Visit(cvt.A, f);
								}
							}
							else
							{
								Visit(fUn.A, f);
							}
						}
						else
						{
							Visit(fBin.A, f);
							Visit(fBin.B, f);
						}
					}
					else
					{
						Visit(ext.A, f);
					}
				}
				else
				{
					Visit(trunc.A, f);
				}
			}
			else
			{
				Visit(un.A, f);
			}
		}
		else
		{
			Visit(bin.A, f);
			Visit(bin.B, f);
		}
		f(e);
	}

	public static bool ReadsMemory(Expr e)
	{
		bool found = false;
		Visit(e, delegate(Expr n)
		{
			if ((n is Load || n is FieldAccess || n is StaticFieldAccess || n is ArrayElem || n is ArrayLength || n is StringLength || n is StringChar || n is CallExpr || n is NewWithCtor || n is NewValue || n is InterfaceInvokeData || n is VirtualInvokeData) ? true : false)
			{
				found = true;
			}
		});
		return found;
	}

	public static bool HasCall(Expr e)
	{
		bool found = false;
		Visit(e, delegate(Expr n)
		{
			if ((n is CallExpr || n is NewObject || n is NewArray || n is BoxOf || n is IsInstOf || n is NewWithCtor || n is NewValue) ? true : false)
			{
				found = true;
			}
		});
		return found;
	}

	public static IEnumerable<Expr> Children(Expr e)
	{
		if (!(e is Bin b))
		{
			if (!(e is Un un))
			{
				if (!(e is Trunc trunc))
				{
					if (!(e is Ext ext))
					{
						if (!(e is FBin b2))
						{
							if (!(e is FUn fUn))
							{
								if (!(e is Cvt cvt))
								{
									if (!(e is Load load))
									{
										if (!(e is FlagsSub s))
										{
											if (!(e is FlagsAdd s2))
											{
												if (!(e is FlagsTest s3))
												{
													if (!(e is FlagsFloat s4))
													{
														if (!(e is FlagsSelect s5))
														{
															if (!(e is CcOf ccOf))
															{
																if (!(e is Cmp c))
																{
																	if (!(e is BoolAnd a))
																	{
																		if (!(e is BoolOr a2))
																		{
																			if (!(e is BoolNot boolNot))
																			{
																				if (!(e is Select s6))
																				{
																					if (!(e is Intrinsic intrinsic))
																					{
																						if (!(e is Pack pack))
																						{
																							if (!(e is Lane lane))
																							{
																								if (!(e is FieldAccess fieldAccess))
																								{
																									if (!(e is ArrayElem ae))
																									{
																										if (!(e is ArrayLength arrayLength))
																										{
																											if (!(e is StringLength stringLength))
																											{
																												if (!(e is StringChar sc))
																												{
																													if (!(e is NewArray newArray))
																													{
																														if (!(e is IsInstOf isInstOf))
																														{
																															if (!(e is BoxOf boxOf))
																															{
																																if (!(e is UnboxOf unboxOf))
																																{
																																	if (!(e is NewWithCtor newWithCtor))
																																	{
																																		if (!(e is NewValue newValue))
																																		{
																																			if (!(e is AddrOf addrOf))
																																			{
																																				if (!(e is MakeStruct makeStruct))
																																				{
																																					if (!(e is StructPart structPart))
																																					{
																																						if (!(e is InterfaceInvokeData interfaceInvokeData))
																																						{
																																							if (!(e is VirtualInvokeData virtualInvokeData))
																																							{
																																								if (!(e is BoxedData boxedData))
																																								{
																																									if (!(e is UnboxValue unboxValue))
																																									{
																																										if (!(e is CallExpr ce))
																																										{
																																											yield break;
																																										}
																																										if (ce.Target is IndirectTarget indirectTarget)
																																										{
																																											yield return indirectTarget.Address;
																																										}
																																										foreach (Expr arg in ce.Args)
																																										{
																																											yield return arg;
																																										}
																																									}
																																									else
																																									{
																																										yield return unboxValue.Obj;
																																									}
																																								}
																																								else
																																								{
																																									yield return boxedData.Obj;
																																								}
																																							}
																																							else
																																							{
																																								yield return virtualInvokeData.Obj;
																																							}
																																						}
																																						else
																																						{
																																							yield return interfaceInvokeData.Obj;
																																						}
																																					}
																																					else
																																					{
																																						yield return structPart.Struct;
																																					}
																																					yield break;
																																				}
																																				foreach (Expr part in makeStruct.Parts)
																																				{
																																					yield return part;
																																				}
																																			}
																																			else
																																			{
																																				yield return addrOf.Inner;
																																			}
																																			yield break;
																																		}
																																		foreach (Expr arg2 in newValue.Args)
																																		{
																																			yield return arg2;
																																		}
																																		yield break;
																																	}
																																	foreach (Expr arg3 in newWithCtor.Args)
																																	{
																																		yield return arg3;
																																	}
																																}
																																else
																																{
																																	yield return unboxOf.Obj;
																																}
																															}
																															else
																															{
																																yield return boxOf.Value;
																															}
																														}
																														else
																														{
																															yield return isInstOf.Obj;
																														}
																													}
																													else
																													{
																														yield return newArray.Length;
																													}
																												}
																												else
																												{
																													yield return sc.Str;
																													yield return sc.Index;
																												}
																											}
																											else
																											{
																												yield return stringLength.Str;
																											}
																										}
																										else
																										{
																											yield return arrayLength.Array;
																										}
																									}
																									else
																									{
																										yield return ae.Array;
																										yield return ae.Index;
																									}
																								}
																								else
																								{
																									yield return fieldAccess.Object;
																								}
																							}
																							else
																							{
																								yield return lane.Vec;
																							}
																							yield break;
																						}
																						foreach (Expr lane2 in pack.Lanes)
																						{
																							yield return lane2;
																						}
																						yield break;
																					}
																					foreach (Expr arg4 in intrinsic.Args)
																					{
																						yield return arg4;
																					}
																				}
																				else
																				{
																					yield return s6.Cond;
																					yield return s6.IfTrue;
																					yield return s6.IfFalse;
																				}
																			}
																			else
																			{
																				yield return boolNot.A;
																			}
																		}
																		else
																		{
																			yield return a2.A;
																			yield return a2.B;
																		}
																	}
																	else
																	{
																		yield return a.A;
																		yield return a.B;
																	}
																}
																else
																{
																	yield return c.A;
																	yield return c.B;
																}
															}
															else
															{
																yield return ccOf.Flags;
															}
														}
														else
														{
															yield return s5.Cond;
															yield return s5.IfTrue;
															yield return s5.IfFalse;
														}
													}
													else
													{
														yield return s4.A;
														yield return s4.B;
													}
												}
												else
												{
													yield return s3.A;
													yield return s3.B;
												}
											}
											else
											{
												yield return s2.A;
												yield return s2.B;
											}
										}
										else
										{
											yield return s.A;
											yield return s.B;
										}
									}
									else
									{
										yield return load.Addr;
									}
								}
								else
								{
									yield return cvt.A;
								}
							}
							else
							{
								yield return fUn.A;
							}
						}
						else
						{
							yield return b2.A;
							yield return b2.B;
						}
					}
					else
					{
						yield return ext.A;
					}
				}
				else
				{
					yield return trunc.A;
				}
			}
			else
			{
				yield return un.A;
			}
		}
		else
		{
			yield return b.A;
			yield return b.B;
		}
	}

	public static void CountVars(Expr e, Dictionary<Var, int> counts)
	{
		Visit(e, delegate(Expr n)
		{
			if (n is VarRef varRef)
			{
				counts[varRef.Var] = counts.GetValueOrDefault(varRef.Var) + 1;
			}
		});
	}
}
