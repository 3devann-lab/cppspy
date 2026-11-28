using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class BodyEmitter
{
	private sealed class DeclNode(Var v) : Node()
	{
		public Var Var { get; } = v;
	}

	private readonly LoweringContext _ctx;

	private readonly CSharpWriter? _w;

	private readonly Constants _constants;

	private readonly bool _cpp;

	private readonly SourceBuilder _sb;

	private readonly Il2CppProgram _p;

	private readonly Il2CppModel _m;

	private readonly Dictionary<Var, string> _names = new Dictionary<Var, string>();

	private readonly HashSet<string> _used = new HashSet<string>();

	private readonly HashSet<Var> _declared = new HashSet<Var>();

	private readonly HashSet<Assign> _declaresHere = new HashSet<Assign>();

	private readonly Dictionary<Block, string> _labels = new Dictionary<Block, string>();

	private const int PrecPrimary = 15;

	private const int PrecUnary = 14;

	private const int PrecMul = 13;

	private const int PrecAdd = 12;

	private const int PrecShift = 11;

	private const int PrecRel = 10;

	private const int PrecEq = 9;

	private const int PrecAnd = 8;

	private const int PrecXor = 7;

	private const int PrecOr = 6;

	private const int PrecCondAnd = 5;

	private const int PrecCondOr = 4;

	private const int PrecTernary = 3;

	[ThreadStatic]
	private static Func<CallExpr, int?>? _operatorLookup;

	public BodyEmitter(LoweringContext ctx, CSharpWriter? writer, SourceBuilder sb, bool cpp = false)
	{
		_ctx = ctx;
		_w = writer;
		_cpp = cpp;
		_constants = writer?.Constants ?? new Constants(ctx.P);
		_sb = sb;
		_p = ctx.P;
		_m = ctx.Model;
	}

	private static void StripDecls(List<Node> nodes)
	{
		nodes.RemoveAll((Node n) => n is DeclNode);
		foreach (Node node in nodes)
		{
			if (!(node is IfNode ifNode))
			{
				if (!(node is WhileNode whileNode))
				{
					if (!(node is ForEachNode forEachNode))
					{
						if (!(node is DoWhileNode doWhileNode))
						{
							if (!(node is ForNode forNode))
							{
								if (!(node is SwitchNode switchNode))
								{
									continue;
								}
								foreach (SwitchCase @case in switchNode.Cases)
								{
									StripDecls(@case.Body);
								}
								if (switchNode.Default != null)
								{
									StripDecls(switchNode.Default);
								}
							}
							else
							{
								StripDecls(forNode.Body);
							}
						}
						else
						{
							StripDecls(doWhileNode.Body);
						}
					}
					else
					{
						StripDecls(forEachNode.Body);
					}
				}
				else
				{
					StripDecls(whileNode.Body);
				}
			}
			else
			{
				StripDecls(ifNode.Then);
				if (ifNode.Else != null)
				{
					StripDecls(ifNode.Else);
				}
			}
		}
	}

	private int? InfixPrecedence(CallExpr ce)
	{
		int num = ((ce.Target is ManagedTarget managedTarget) ? managedTarget.MethodIndex : ((VirtualTarget)ce.Target).MethodIndex);
		MethodInfo methodInfo = _p.Methods[num];
		if (!methodInfo.IsStatic)
		{
			return null;
		}
		string text = BinaryOperator(methodInfo.Name);
		if (text != null)
		{
			int length = text.Length;
			if (length == 1)
			{
				switch (text[0])
				{
				case '<':
				case '>':
					break;
				case '%':
				case '*':
				case '/':
					return 13;
				case '+':
				case '-':
					return 12;
				default:
					goto IL_0150;
				}
				goto IL_0132;
			}
			if (length == 2)
			{
				switch (text[0])
				{
				case '=':
					if (text == "==")
					{
						goto IL_0128;
					}
					goto IL_0150;
				case '!':
					if (text == "!=")
					{
						goto IL_0128;
					}
					goto IL_0150;
				case '<':
					break;
				case '>':
					goto IL_0118;
				default:
					goto IL_0150;
					IL_0128:
					return 9;
				}
				if (text == "<=")
				{
					goto IL_0132;
				}
			}
		}
		goto IL_0150;
		IL_0132:
		return 10;
		IL_0118:
		if (text == ">=")
		{
			goto IL_0132;
		}
		goto IL_0150;
		IL_0150:
		return null;
	}

	public void WriteBody(List<Node> body)
	{
		_operatorLookup = InfixPrecedence;
		StripDecls(body);
		if (body.Count > 0)
		{
			if (body[body.Count - 1] is ReturnNode { Value: null })
			{
				body.RemoveAt(body.Count - 1);
			}
		}
		foreach (Var paramVar in _ctx.ParamVars)
		{
			string text = ((_cpp && paramVar.Name == "this") ? "__this" : paramVar.Name);
			_names[paramVar] = text;
			_used.Add(text);
			_declared.Add(paramVar);
		}
		NameVariables(body);
		PlaceDeclarations(body);
		_sb.Line("{");
		_sb.Indent();
		foreach (string item in _ctx.Fn.Notes.Concat(_ctx.Notes).Distinct())
		{
			_sb.Line("// " + item);
		}
		WriteNodes(body);
		_sb.Unindent();
		_sb.Line("}");
	}

	private void NameVariables(List<Node> body)
	{
		List<Var> vars = new List<Var>();
		Collect(body);
		foreach (Var item in vars)
		{
			if (!_names.ContainsKey(item))
			{
				string text = SuggestName(item);
				string text2 = text;
				int num = 2;
				while (!_used.Add(text2))
				{
					text2 = text + num;
					num++;
				}
				_names[item] = text2;
			}
		}
		void Collect(IEnumerable<Node> nodes)
		{
			foreach (Node node in nodes)
			{
				if (!(node is StmtNode stmtNode))
				{
					if (!(node is IfNode ifNode))
					{
						if (!(node is WhileNode whileNode))
						{
							if (!(node is ForEachNode forEachNode))
							{
								if (!(node is DoWhileNode doWhileNode))
								{
									if (!(node is ForNode forNode))
									{
										if (!(node is SwitchNode switchNode))
										{
											if (!(node is ReturnNode returnNode))
											{
												if (node is ThrowNode throwNode)
												{
													CollectExpr(throwNode.Value, vars);
												}
											}
											else if ((object)returnNode.Value != null)
											{
												CollectExpr(returnNode.Value, vars);
											}
										}
										else
										{
											CollectExpr(switchNode.Value, vars);
											foreach (SwitchCase @case in switchNode.Cases)
											{
												Collect(@case.Body);
											}
											if (switchNode.Default != null)
											{
												Collect(switchNode.Default);
											}
										}
									}
									else
									{
										Collect(forNode.Init);
										CollectExpr(forNode.Cond, vars);
										Collect(forNode.Step);
										Collect(forNode.Body);
									}
								}
								else
								{
									CollectExpr(doWhileNode.Cond, vars);
									Collect(doWhileNode.Body);
								}
							}
							else
							{
								if (!vars.Contains(forEachNode.Item))
								{
									vars.Add(forEachNode.Item);
								}
								CollectExpr(forEachNode.Collection, vars);
								Collect(forEachNode.Body);
							}
						}
						else
						{
							if ((object)whileNode.Cond != null)
							{
								CollectExpr(whileNode.Cond, vars);
							}
							Collect(whileNode.Body);
						}
					}
					else
					{
						CollectExpr(ifNode.Cond, vars);
						Collect(ifNode.Then);
						if (ifNode.Else != null)
						{
							Collect(ifNode.Else);
						}
					}
				}
				else
				{
					foreach (Var item2 in stmtNode.Stmt.Defs())
					{
						if (!vars.Contains(item2))
						{
							vars.Add(item2);
						}
					}
					foreach (Expr item3 in stmtNode.Stmt.Operands())
					{
						CollectExpr(item3, vars);
					}
				}
			}
		}
	}

	private static void CollectExpr(Expr e, List<Var> vars)
	{
		ExprUtil.Visit(e, delegate(Expr n)
		{
			if (n is VarRef varRef && !vars.Contains(varRef.Var))
			{
				vars.Add(varRef.Var);
			}
		});
	}

	private string SuggestName(Var v)
	{
		Expr expr = ((v.Def is Assign assign) ? assign.Value : null);
		string text;
		if (!(expr is FieldAccess fieldAccess))
		{
			if (!(expr is StaticFieldAccess staticFieldAccess))
			{
				if (expr is CallExpr callExpr)
				{
					CallTarget target = callExpr.Target;
					if (!(target is ManagedTarget managedTarget))
					{
						if (!(target is VirtualTarget virtualTarget))
						{
							goto IL_0169;
						}
						text = MethodHint(virtualTarget.MethodIndex);
					}
					else
					{
						text = MethodHint(managedTarget.MethodIndex);
					}
				}
				else if (!(expr is NewWithCtor newWithCtor))
				{
					if (!(expr is NewObject newObject))
					{
						if (!(expr is NewArray))
						{
							if (!(expr is StringLit))
							{
								if (!(expr is ArrayElem))
								{
									if (!(expr is ArrayLength) && !(expr is StringLength))
									{
										if (!(expr is BoxOf))
										{
											goto IL_0169;
										}
										text = "obj";
									}
									else
									{
										text = "length";
									}
								}
								else
								{
									text = "item";
								}
							}
							else
							{
								text = "text";
							}
						}
						else
						{
							text = "array";
						}
					}
					else
					{
						text = TypeHint(newObject.TypeIndex);
					}
				}
				else
				{
					text = TypeHint(newWithCtor.TypeIndex);
				}
			}
			else
			{
				text = FieldHint(staticFieldAccess.FieldIndex);
			}
		}
		else
		{
			text = FieldHint(fieldAccess.FieldIndex);
		}
		goto IL_016c;
		IL_0169:
		text = null;
		goto IL_016c;
		IL_016c:
		string text2 = text;
		if (text2 == null)
		{
			CsType value;
			CsType csType = (_ctx.Types.TryGetValue(v, out value) ? value : v.Type);
			switch (csType.Kind)
			{
			case CsKind.Bool:
				text = "flag";
				break;
			case CsKind.Int:
				text = "num";
				break;
			case CsKind.Float:
			case CsKind.Double:
				text = "num";
				break;
			case CsKind.Ref:
				if (csType.Name == "string")
				{
					text = "text";
					break;
				}
				goto case CsKind.Struct;
			case CsKind.Struct:
			{
				TypeRef typeRef = csType.Ref;
				text = ((typeRef != null && typeRef.TypeDef >= 0) ? LowerFirst(TypeTable.StripArity(_p.Types[typeRef.TypeDef].Name)) : "obj");
				break;
			}
			default:
				text = ((v.Class == RegClass.Float) ? "num" : "val");
				break;
			}
			text2 = text;
		}
		return Il2CppLowering.Sanitize(text2);
	}

	private string? FieldHint(int fieldIndex)
	{
		if (fieldIndex < 0 || fieldIndex >= _p.Meta.Fields.Length)
		{
			return null;
		}
		return Tidy(_p.FieldDisplayName(fieldIndex));
	}

	private string? MethodHint(int methodIndex)
	{
		string text = _p.Methods[methodIndex].Name;
		if (text.StartsWith("get_", StringComparison.Ordinal))
		{
			text = text.Substring(4);
		}
		else if (text.StartsWith("Get", StringComparison.Ordinal) && text.Length > 3)
		{
			text = text.Substring(3);
		}
		else if (text.StartsWith("Create", StringComparison.Ordinal) && text.Length > 6)
		{
			text = text.Substring(6);
		}
		else if (text.StartsWith("Find", StringComparison.Ordinal) && text.Length > 4)
		{
			text = text.Substring(4);
		}
		else if ((text == ".ctor" || text == ".cctor") ? true : false)
		{
			return null;
		}
		if (text.Length != 0)
		{
			return Tidy(text);
		}
		return null;
	}

	private string? TypeHint(int typeIndex)
	{
		TypeRef typeRef = _p.TypeTable.Get(typeIndex);
		if (typeRef.TypeDef < 0)
		{
			return null;
		}
		return LowerFirst(_p.Types[typeRef.TypeDef].Name);
	}

	private static string Tidy(string n)
	{
		n = n.TrimStart('_');
		if (n.StartsWith("m_", StringComparison.Ordinal))
		{
			n = n.Substring(2);
		}
		if (n.IndexOf('<') == 0)
		{
			int num = n.IndexOf('>');
			n = ((num > 1) ? n.Substring(1, num - 1) : "value");
		}
		return LowerFirst((n.Length == 0) ? "value" : n);
	}

	private static string LowerFirst(string s)
	{
		if (s.Length != 0)
		{
			return char.ToLowerInvariant(s[0]) + s.Substring(1);
		}
		return s;
	}

	private void PlaceDeclarations(List<Node> root)
	{
		Dictionary<Var, List<List<(List<Node> List, int Index)>>> refs = new Dictionary<Var, List<List<(List<Node>, int)>>>();
		Dictionary<Var, (Assign Stmt, List<Node> List, int Index)> firstAssign = new Dictionary<Var, (Assign, List<Node>, int)>();
		List<(List<Node> List, int Index)> stack = new List<(List<Node>, int)>();
		Walk(root);
		List<(List<Node> List, int Index, Var Var)> list = new List<(List<Node> List, int Index, Var Var)>();
		foreach (KeyValuePair<Var, List<List<(List<Node>, int)>>> item3 in refs)
		{
			item3.Deconstruct(out var key, out var value);
			Var var = key;
			List<List<(List<Node>, int)>> list2 = value;
			List<(List<Node>, int)> list3 = new List<(List<Node>, int)>(list2[0]);
			foreach (List<(List<Node>, int)> item4 in list2.Skip(1))
			{
				int i;
				for (i = 0; i < list3.Count && i < item4.Count && list3[i].Item1 == item4[i].Item1 && (i >= list3.Count - 1 || i >= item4.Count - 1 || list3[i].Item2 == item4[i].Item2); i++)
				{
				}
				list3.RemoveRange(i, list3.Count - i);
			}
			if (list3.Count == 0)
			{
				list3.Add((root, 0));
			}
			List<Node> lca = list3[list3.Count - 1].Item1;
			int num = int.MaxValue;
			foreach (List<(List<Node>, int)> item5 in list2)
			{
				int num2 = item5.FindIndex(((List<Node> List, int Index) x) => x.List == lca);
				if (num2 >= 0)
				{
					num = Math.Min(num, item5[num2].Item2);
				}
			}
			if (num == int.MaxValue)
			{
				num = 0;
			}
			if (firstAssign.TryGetValue(var, out (Assign, List<Node>, int) value2) && value2.Item2 == lca && value2.Item3 == num)
			{
				_declaresHere.Add(value2.Item1);
			}
			else
			{
				list.Add((lca, num, var));
			}
		}
		foreach (IGrouping<List<Node>, (List<Node> List, int Index, Var Var)> item6 in from tuple in list
			group tuple by tuple.List)
		{
			foreach (var item7 in from tuple in item6
				orderby tuple.Index descending, _names.GetValueOrDefault(tuple.Var)
				select tuple)
			{
				item6.Key.Insert(item7.Item2, new DeclNode(item7.Item3));
			}
		}
		void Note(Var v, bool isDef, Stmt? s)
		{
			if (!_declared.Contains(v))
			{
				if (!refs.TryGetValue(v, out List<List<(List<Node>, int)>> value3))
				{
					value3 = (refs[v] = new List<List<(List<Node>, int)>>());
				}
				value3.Add(new List<(List<Node>, int)>(stack));
				if (isDef && s is Assign item && !firstAssign.ContainsKey(v))
				{
					Dictionary<Var, (Assign Stmt, List<Node> List, int Index)> dictionary = firstAssign;
					List<(List<Node> List, int Index)> list5 = stack;
					List<Node> item2 = list5[list5.Count - 1].List;
					List<(List<Node> List, int Index)> list6 = stack;
					dictionary[v] = (item, item2, list6[list6.Count - 1].Index);
				}
			}
		}
		void NoteExpr(Expr e)
		{
			ExprUtil.Visit(e, delegate(Expr n)
			{
				if (n is VarRef varRef)
				{
					Note(varRef.Var, isDef: false, null);
				}
			});
		}
		void Walk(List<Node> list4)
		{
			for (int j = 0; j < list4.Count; j++)
			{
				stack.Add((list4, j));
				Node node = list4[j];
				if (!(node is StmtNode stmtNode))
				{
					if (!(node is IfNode ifNode))
					{
						if (!(node is WhileNode whileNode))
						{
							if (!(node is ForEachNode forEachNode))
							{
								if (!(node is DoWhileNode doWhileNode))
								{
									if (!(node is ForNode forNode))
									{
										if (!(node is SwitchNode switchNode))
										{
											if (!(node is ReturnNode returnNode))
											{
												if (node is ThrowNode throwNode)
												{
													NoteExpr(throwNode.Value);
												}
											}
											else if ((object)returnNode.Value != null)
											{
												NoteExpr(returnNode.Value);
											}
										}
										else
										{
											NoteExpr(switchNode.Value);
											foreach (SwitchCase @case in switchNode.Cases)
											{
												Walk(@case.Body);
											}
											if (switchNode.Default != null)
											{
												Walk(switchNode.Default);
											}
										}
									}
									else
									{
										Walk(forNode.Init);
										NoteExpr(forNode.Cond);
										Walk(forNode.Step);
										Walk(forNode.Body);
									}
								}
								else
								{
									Walk(doWhileNode.Body);
									NoteExpr(doWhileNode.Cond);
								}
							}
							else
							{
								_declared.Add(forEachNode.Item);
								NoteExpr(forEachNode.Collection);
								Walk(forEachNode.Body);
							}
						}
						else
						{
							if ((object)whileNode.Cond != null)
							{
								NoteExpr(whileNode.Cond);
							}
							Walk(whileNode.Body);
						}
					}
					else
					{
						NoteExpr(ifNode.Cond);
						Walk(ifNode.Then);
						if (ifNode.Else != null)
						{
							Walk(ifNode.Else);
						}
					}
				}
				else
				{
					foreach (Expr item8 in stmtNode.Stmt.Operands())
					{
						NoteExpr(item8);
					}
					foreach (Var item9 in stmtNode.Stmt.Defs())
					{
						Note(item9, isDef: true, stmtNode.Stmt);
					}
				}
				stack.RemoveAt(stack.Count - 1);
			}
		}
	}

	private void WriteNodes(List<Node> nodes)
	{
		foreach (Node node in nodes)
		{
			WriteNode(node);
		}
	}

	private void WriteBlock(List<Node> nodes)
	{
		_sb.Line("{");
		_sb.Indent();
		WriteNodes(nodes);
		_sb.Unindent();
		_sb.Line("}");
	}

	private string LabelName(Block b)
	{
		if (!_labels.TryGetValue(b, out string value))
		{
			return _labels[b] = $"IL_{b.Addr:X}";
		}
		return value;
	}

	private void WriteNode(Node node)
	{
		if (!(node is DeclNode declNode))
		{
			if (!(node is StmtNode stmtNode))
			{
				if (!(node is IfNode ifNode))
				{
					if (!(node is ForEachNode forEachNode))
					{
						if (!(node is WhileNode whileNode))
						{
							if (!(node is DoWhileNode doWhileNode))
							{
								if (!(node is ForNode forNode))
								{
									if (!(node is SwitchNode s))
									{
										if (!(node is BreakNode))
										{
											if (!(node is ContinueNode))
											{
												if (!(node is ReturnNode returnNode))
												{
													if (!(node is ThrowNode throwNode))
													{
														if (!(node is GotoNode gotoNode))
														{
															if (!(node is LabelNode labelNode))
															{
																if (node is CommentNode commentNode)
																{
																	_sb.Line("// " + commentNode.Text);
																}
															}
															else
															{
																_sb.Unindent();
																_sb.Line(LabelName(labelNode.Target) + ":");
																_sb.Indent();
															}
														}
														else
														{
															_sb.Line("goto " + LabelName(gotoNode.Target) + ";");
														}
													}
													else if (_cpp)
													{
														_sb.Write("IL2CPP_RAISE_MANAGED_EXCEPTION(");
														WriteExpr(throwNode.Value, 0);
														_sb.Line(", NULL);");
													}
													else
													{
														_sb.Write("throw ");
														WriteExpr(throwNode.Value, 0);
														_sb.Line(";");
													}
												}
												else if ((object)returnNode.Value == null)
												{
													_sb.Line("return;");
												}
												else
												{
													_sb.Write("return ");
													WriteCoerced(returnNode.Value, _m.ToCs(_ctx.Sig.Return));
													_sb.Line(";");
												}
											}
											else
											{
												_sb.Line("continue;");
											}
										}
										else
										{
											_sb.Line("break;");
										}
									}
									else
									{
										WriteSwitch(s);
									}
								}
								else
								{
									_sb.Write("for (");
									WriteInline(forNode.Init);
									_sb.Write("; ");
									WriteCondition(forNode.Cond);
									_sb.Write("; ");
									WriteInline(forNode.Step);
									_sb.Line(")");
									WriteBlock(forNode.Body);
								}
							}
							else
							{
								_sb.Line("do");
								WriteBlock(doWhileNode.Body);
								_sb.Write("while (");
								WriteCondition(doWhileNode.Cond);
								_sb.Line(");");
							}
						}
						else
						{
							_sb.Write("while (");
							if ((object)whileNode.Cond == null)
							{
								_sb.Write("true");
							}
							else
							{
								WriteCondition(whileNode.Cond);
							}
							_sb.Line(")");
							WriteBlock(whileNode.Body);
						}
					}
					else
					{
						if (_cpp)
						{
							_sb.Write("for (auto ");
							_sb.Write(_names[forEachNode.Item] + " : ");
							WriteExpr(forEachNode.Collection, 0);
							_sb.Line(")");
						}
						else
						{
							_sb.Write("foreach (");
							WriteVarType(forEachNode.Item);
							_sb.Write(" " + _names[forEachNode.Item] + " in ");
							WriteExpr(forEachNode.Collection, 0);
							_sb.Line(")");
						}
						WriteBlock(forEachNode.Body);
					}
					return;
				}
				_sb.Write("if (");
				WriteCondition(ifNode.Cond);
				_sb.Line(")");
				WriteBlock(ifNode.Then);
				List<Node> list = ifNode.Else;
				if (list != null && list.Count > 0)
				{
					if (ifNode.Else.Count == 1 && ifNode.Else[0] is IfNode node2)
					{
						_sb.Write("else ");
						WriteNode(node2);
					}
					else
					{
						_sb.Line("else");
						WriteBlock(ifNode.Else);
					}
				}
			}
			else
			{
				WriteStmt(stmtNode.Stmt);
			}
		}
		else
		{
			WriteVarType(declNode.Var);
			_sb.Line(" " + _names[declNode.Var] + ";");
			_declared.Add(declNode.Var);
		}
	}

	private void WriteInline(List<Node> nodes)
	{
		bool flag = true;
		foreach (Node node in nodes)
		{
			if (!(node is StmtNode { Stmt: Assign stmt }))
			{
				continue;
			}
			if (!flag)
			{
				_sb.Write(", ");
			}
			flag = false;
			if (_declaresHere.Contains(stmt) || !_declared.Contains(stmt.Dst) || !TryWriteCompound(stmt, asStatement: false))
			{
				if (_declaresHere.Contains(stmt) && _declared.Add(stmt.Dst))
				{
					WriteVarType(stmt.Dst);
					_sb.Write(" ");
				}
				_sb.Write(_names[stmt.Dst] + " = ");
				WriteCoerced(stmt.Value, TypeOfVar(stmt.Dst));
			}
		}
	}

	private void WriteSwitch(SwitchNode s)
	{
		Expr expr = s.Value;
		long num = 0L;
		if (expr is Bin { Op: BinOp.Sub, B: Const b } bin)
		{
			expr = bin.A;
			num = b.Value;
		}
		else if (expr is Bin { Op: BinOp.Add, B: Const b2 } bin2)
		{
			expr = bin2.A;
			num = -b2.Value;
		}
		_sb.Write("switch (");
		WriteExpr(expr, 0);
		_sb.Line(")");
		_sb.Line("{");
		_sb.Indent();
		foreach (SwitchCase @case in s.Cases)
		{
			foreach (long value in @case.Values)
			{
				_sb.Line($"case {value + num}:");
			}
			_sb.Indent();
			WriteNodes(@case.Body);
			_sb.Unindent();
		}
		if (s.Default != null)
		{
			_sb.Line("default:");
			_sb.Indent();
			WriteNodes(s.Default);
			_sb.Unindent();
		}
		_sb.Unindent();
		_sb.Line("}");
	}

	private bool TryWriteCompound(Assign a, bool asStatement)
	{
		if (!TypeOfVar(a.Dst).IsInteger || TypeOfVar(a.Dst).Kind == CsKind.Bool)
		{
			return false;
		}
		Bin bin = StripWidth(a.Value) as Bin;
		Const obj = default(Const);
		bool flag;
		if ((object)bin != null)
		{
			BinOp op = bin.Op;
			if (op <= BinOp.Sub)
			{
				obj = bin.B as Const;
				if ((object)obj != null)
				{
					flag = true;
					goto IL_0061;
				}
			}
		}
		flag = false;
		goto IL_0061;
		IL_0061:
		if (!flag || !(StripWidth(bin.A) is VarRef varRef) || varRef.Var != a.Dst)
		{
			return false;
		}
		string text = _names[a.Dst];
		long num = obj.Value;
		if (bin.Op == BinOp.Sub)
		{
			num = -num;
		}
		if (num == 1)
		{
			_sb.Write(text + "++");
		}
		else if (num == -1)
		{
			_sb.Write(text + "--");
		}
		else if (num > 0)
		{
			_sb.Write($"{text} += {num}");
		}
		else
		{
			_sb.Write($"{text} -= {-num}");
		}
		if (asStatement)
		{
			_sb.Line(";");
		}
		return true;
	}

	private void WriteStmt(Stmt s)
	{
		if (!(s is Assign assign))
		{
			if (!(s is StoreStmt st))
			{
				if (!(s is ExprStmt exprStmt))
				{
					if (!(s is AsmStmt asmStmt))
					{
						if (s is CallStmt callStmt)
						{
							_sb.Line("/* unresolved call to " + IrPrinter.Target(callStmt.Target) + " */");
						}
					}
					else
					{
						_sb.Line("/* asm: " + asmStmt.Text.Replace("*/", "* /") + " */");
					}
				}
				else if (!TryWriteAccessorStatement(exprStmt.Value))
				{
					WriteExpr(exprStmt.Value, 0);
					_sb.Line(";");
				}
			}
			else
			{
				WriteStore(st);
			}
		}
		else if (!(assign.Value is Undef) && (_declaresHere.Contains(assign) || !_declared.Contains(assign.Dst) || !TryWriteCompound(assign, asStatement: true)))
		{
			CsType expected = TypeOfVar(assign.Dst);
			if (_declaresHere.Contains(assign) && _declared.Add(assign.Dst))
			{
				WriteVarType(assign.Dst);
				_sb.Write(" ");
			}
			_sb.Write(_names[assign.Dst] + " = ");
			WriteCoerced(assign.Value, expected);
			_sb.Line(";");
		}
	}

	private void WriteStore(StoreStmt st)
	{
		if (st.IsLValue)
		{
			WriteExpr(st.Address, 15);
			_sb.Write(" = ");
			WriteCoerced(st.Value, TypeOf(st.Address));
			_sb.Line(";");
			return;
		}
		string text = ((!st.IsFloat) ? (st.Bytes switch
		{
			1 => "byte", 
			2 => "ushort", 
			4 => "int", 
			_ => "long", 
		}) : ((st.Bytes == 8) ? "double" : "float"));
		string text2 = text;
		_sb.Write("*(" + text2 + "*)(");
		WriteExpr(st.Address, 0);
		_sb.Write(") = ");
		WriteExpr(st.Value, 2);
		_sb.Line(";");
	}

	private bool TryWriteAccessorStatement(Expr e)
	{
		if (_cpp)
		{
			return false;
		}
		CallExpr callExpr = e as CallExpr;
		bool flag;
		if ((object)callExpr != null)
		{
			CallTarget target = callExpr.Target;
			if (target is ManagedTarget || target is VirtualTarget)
			{
				flag = true;
				goto IL_0036;
			}
		}
		flag = false;
		goto IL_0036;
		IL_0036:
		if (!flag)
		{
			return false;
		}
		int num = ((callExpr.Target is ManagedTarget managedTarget) ? managedTarget.MethodIndex : ((VirtualTarget)callExpr.Target).MethodIndex);
		MethodInfo methodInfo = _p.Methods[num];
		MethodSig methodSig = _m.Sig(num);
		if (methodInfo.Name.StartsWith("set_", StringComparison.Ordinal) && methodSig.Params.Length == 1 && callExpr.Args.Count == (methodSig.IsStatic ? 1 : 2))
		{
			WriteMemberTarget(callExpr, methodSig, num, methodInfo.Name.Substring(4));
			_sb.Write(" = ");
			List<Expr> args = callExpr.Args;
			WriteCoerced(args[args.Count - 1], _m.ToCs(methodSig.Params[0].Type));
			_sb.Line(";");
			return true;
		}
		if ((methodInfo.Name.StartsWith("add_", StringComparison.Ordinal) || methodInfo.Name.StartsWith("remove_", StringComparison.Ordinal)) && methodSig.Params.Length == 1 && callExpr.Args.Count == (methodSig.IsStatic ? 1 : 2))
		{
			bool flag2 = methodInfo.Name.StartsWith("add_", StringComparison.Ordinal);
			WriteMemberTarget(callExpr, methodSig, num, methodInfo.Name.Substring(flag2 ? 4 : 7));
			_sb.Write(flag2 ? " += " : " -= ");
			List<Expr> args2 = callExpr.Args;
			WriteExpr(args2[args2.Count - 1], 2);
			_sb.Line(";");
			return true;
		}
		return false;
	}

	private void WriteMemberTarget(CallExpr ce, MethodSig sig, int mi, string member)
	{
		if (sig.IsStatic)
		{
			WriteTypeRef(_m.ClassType(sig.DeclaringType).Ref);
		}
		else
		{
			WriteExpr(StripAddress(ce.Args[0]), 15);
		}
		_sb.Write(".");
		_sb.Ref(member, RefKind.Method, mi);
	}

	private CsType TypeOfVar(Var v)
	{
		if (!_ctx.Types.TryGetValue(v, out CsType value) || !value.IsKnown)
		{
			return v.Type;
		}
		return value;
	}

	private CsType TypeOf(Expr e)
	{
		return Il2CppLowering.TypeOf(_ctx, e);
	}

	private void WriteVarType(Var v)
	{
		CsType csType = TypeOfVar(v);
		if (csType.IsKnown)
		{
			WriteType(csType);
			return;
		}
		if (v.Class == RegClass.Float)
		{
			_sb.Write((v.Bits == 64) ? "double" : "float");
			return;
		}
		SourceBuilder sb = _sb;
		object s;
		if (v.Def is Assign assign)
		{
			Expr value = assign.Value;
			if (value.Bits == 32)
			{
				s = "int";
				goto IL_0076;
			}
		}
		s = "long";
		goto IL_0076;
		IL_0076:
		sb.Write((string)s);
	}

	private void WriteTypeRef(TypeRef t)
	{
		if (_cpp)
		{
			CppNames.WriteType(_sb, _p, t);
		}
		else
		{
			_w.WriteTypeRef(t);
		}
	}

	private void WriteType(CsType t)
	{
		if (_cpp)
		{
			WriteCppCsType(t);
			return;
		}
		TypeRef typeRef = t.Ref;
		if (typeRef != null && t.Kind != CsKind.Pointer)
		{
			WriteTypeRef(new TypeRef
			{
				Code = typeRef.Code,
				TypeDef = typeRef.TypeDef,
				Args = typeRef.Args,
				Element = typeRef.Element,
				Rank = typeRef.Rank,
				GenericParam = typeRef.GenericParam
			});
			return;
		}
		if (t.Kind == CsKind.Pointer)
		{
			TypeRef typeRef2 = t.Ref;
			if (typeRef2 != null)
			{
				WriteTypeRef(new TypeRef
				{
					Code = typeRef2.Code,
					TypeDef = typeRef2.TypeDef,
					Args = typeRef2.Args,
					Element = typeRef2.Element,
					Rank = typeRef2.Rank
				});
				return;
			}
		}
		_sb.Write((t.Name.Length > 0) ? t.Name : "var");
	}

	private void WriteCppCsType(CsType t)
	{
		TypeRef typeRef = t.Ref;
		if (typeRef != null)
		{
			CppNames.WriteType(_sb, _p, typeRef);
			return;
		}
		SourceBuilder sb = _sb;
		sb.Write(t.Kind switch
		{
			CsKind.Bool => "bool", 
			CsKind.Float => "float", 
			CsKind.Double => "double", 
			CsKind.Void => "void", 
			CsKind.Int => t.Bits switch
			{
				8 => t.Signed ? "int8_t" : "uint8_t", 
				16 => t.Signed ? "int16_t" : "uint16_t", 
				32 => t.Signed ? "int32_t" : "uint32_t", 
				_ => t.Signed ? "int64_t" : "uint64_t", 
			}, 
			CsKind.Ref => (!(t.Name == "string")) ? "RuntimeObject*" : "String_t*", 
			_ => "intptr_t", 
		});
	}

	private void WriteCondition(Expr e)
	{
		WriteExpr(Boolify(e), 0);
	}

	private Expr Boolify(Expr e)
	{
		e = Simplify.Fold(e);
		Expr expr = e;
		if (expr is Cmp { Cc: var cc } cmp)
		{
			if (cc <= Cc.Ne)
			{
				if (cmp.B is Const { Value: 0L })
				{
					Expr expr2 = StripWidth(cmp.A);
					if (expr2 is Bin { Op: BinOp.And, B: Const b } bin && b.Value == 1 && TypeOf(StripWidth(bin.A)).Kind == CsKind.Bool)
					{
						expr2 = StripWidth(bin.A);
					}
					CsType csType = TypeOf(expr2);
					if (csType.Kind == CsKind.Bool)
					{
						if (cmp.Cc != Cc.Ne)
						{
							return new BoolNot(expr2);
						}
						return expr2;
					}
					if (csType.Kind == CsKind.Ref)
					{
						return new Cmp(cmp.Cc, expr2, new NullConst());
					}
					if (expr2 is Select { IfTrue: Const ifTrue } obj2 && ifTrue.Value == 1 && obj2.IfFalse is Const { Value: 0L })
					{
						if (cmp.Cc != Cc.Ne)
						{
							return new BoolNot(Boolify(obj2.Cond));
						}
						return Boolify(obj2.Cond);
					}
					return cmp;
				}
			}
			else
			{
				Expr a = cmp.A;
				if (cmp.B is Const { Value: 0L })
				{
					Cmp cmp2 = cmp;
					if (TypeOf(a).Kind == CsKind.Ref)
					{
						return new Cmp(cmp2.Cc, a, new NullConst());
					}
				}
			}
		}
		else
		{
			if (expr is BoolNot boolNot)
			{
				return Simplify.Fold(new BoolNot(Boolify(boolNot.A)));
			}
			if (expr is BoolAnd boolAnd)
			{
				return new BoolAnd(Boolify(boolAnd.A), Boolify(boolAnd.B));
			}
			if (expr is BoolOr boolOr)
			{
				return new BoolOr(Boolify(boolOr.A), Boolify(boolOr.B));
			}
			if (expr is Select obj5)
			{
				return new Select(Boolify(obj5.Cond), obj5.IfTrue, obj5.IfFalse);
			}
			if (expr is Ext || expr is Trunc || (expr is Bin { Op: BinOp.And, B: Const b2 } && b2.Value == 1))
			{
				Expr expr3 = StripWidth((e is Bin bin3) ? bin3.A : e);
				if (TypeOf(expr3).Kind == CsKind.Bool)
				{
					return expr3;
				}
				return e;
			}
		}
		return e;
	}

	private static Expr StripWidth(Expr e)
	{
		while (true)
		{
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

	private void WriteCoerced(Expr e, CsType expected)
	{
		e = Simplify.Fold(e);
		if (expected.Kind == CsKind.Bool)
		{
			Expr expr = Boolify(e);
			if (expr is Const obj)
			{
				_sb.Write((obj.Value != 0L) ? "true" : "false");
			}
			else if (expr is Select { IfTrue: Const ifTrue } obj2 && ifTrue.Value == 1 && obj2.IfFalse is Const { Value: 0L })
			{
				WriteExpr(Boolify(obj2.Cond), 0);
			}
			else if (expr is Select { IfTrue: Const { Value: 0L } } obj4 && obj4.IfFalse is Const obj5 && obj5.Value == 1)
			{
				WriteExpr(Simplify.Fold(new BoolNot(Boolify(obj4.Cond))), 0);
			}
			else if (expr is Bin { Op: BinOp.And, B: Const b } bin && b.Value == 1 && TypeOf(StripWidth(bin.A)).Kind == CsKind.Bool)
			{
				WriteExpr(StripWidth(bin.A), 0);
			}
			else
			{
				WriteExpr(expr, 0);
			}
			return;
		}
		if (expected.Kind == CsKind.Ref && e is Const { Value: 0L })
		{
			_sb.Write(_cpp ? "NULL" : "null");
			return;
		}
		if (expected.Kind == CsKind.Int)
		{
			TypeRef typeRef = expected.Ref;
			if (typeRef != null && typeRef.TypeDef >= 0 && _p.Types[typeRef.TypeDef].IsEnum && e is Const obj7)
			{
				long value = ((expected.Bits >= 64) ? obj7.Value : Simplify.SignExtend(obj7.Value, expected.Bits));
				_sb.Write(_constants.Format(typeRef, ConvertToUnderlying(typeRef, value)));
				return;
			}
		}
		if (expected.Kind == CsKind.Int && expected.Name == "char" && e is Const obj8)
		{
			_sb.Write("'" + Constants.EscapeString(((char)obj8.Value).ToString()).Replace("\"", "\\\"") + "'");
		}
		else
		{
			WriteExpr(e, 2);
		}
	}

	private object ConvertToUnderlying(TypeRef enumType, long value)
	{
		return value;
	}

	private static int Prec(Expr e)
	{
		if (!(e is Const obj))
		{
			if (!(e is FConst fConst))
			{
				int result;
				if (!(e is Bin bin))
				{
					if (!(e is FBin { Op: var op } fBin))
					{
						if (!(e is Cmp { Cc: var cc }))
						{
							if (!(e is BoolAnd))
							{
								if (!(e is BoolOr))
								{
									if (e is BoolNot boolNot)
									{
										if (boolNot.A is CallExpr callExpr)
										{
											CallTarget target = callExpr.Target;
											if (target is ManagedTarget || target is VirtualTarget)
											{
												List<Expr> args = callExpr.Args;
												if (args != null && args.Count == 2 && OperatorPrecedence(callExpr) == 9)
												{
													return 9;
												}
											}
										}
									}
									else if (!(e is Un) && !(e is Ext) && !(e is Trunc))
									{
										if (e is FUn fUn)
										{
											if (fUn.Op == FOp.Neg)
											{
												goto IL_02a0;
											}
										}
										else
										{
											if (e is Select)
											{
												return 3;
											}
											if (e is Cvt)
											{
												return 14;
											}
											if (e is CallExpr callExpr2)
											{
												CallTarget target2 = callExpr2.Target;
												if (target2 is ManagedTarget || target2 is VirtualTarget)
												{
													List<Expr> args2 = callExpr2.Args;
													if (args2 != null && args2.Count == 2)
													{
														int? num = OperatorPrecedence(callExpr2);
														if (num.HasValue)
														{
															return num.GetValueOrDefault();
														}
													}
												}
											}
										}
										return 15;
									}
									goto IL_02a0;
								}
								return 4;
							}
							return 5;
						}
						bool flag = cc <= Cc.Ne;
						return flag ? 9 : 10;
					}
					if (op - 2 <= FOp.Sub)
					{
						result = 13;
					}
					else
					{
						FOp op2 = fBin.Op;
						bool flag2 = op2 <= FOp.Sub;
						result = (flag2 ? 12 : 15);
					}
					return result;
				}
				switch (bin.Op)
				{
				case BinOp.Mul:
				case BinOp.SDiv:
				case BinOp.UDiv:
					result = 13;
					break;
				case BinOp.Add:
				case BinOp.Sub:
					result = 12;
					break;
				case BinOp.Shl:
				case BinOp.LShr:
				case BinOp.AShr:
					result = 11;
					break;
				case BinOp.And:
					result = 8;
					break;
				case BinOp.Xor:
					result = 7;
					break;
				case BinOp.Or:
					result = 6;
					break;
				default:
					result = 15;
					break;
				}
				return result;
			}
			return (fConst.Value < 0.0) ? 14 : 15;
		}
		return (obj.Value < 0) ? 14 : 15;
		IL_02a0:
		return 14;
	}

	private static int? OperatorPrecedence(CallExpr ce)
	{
		return _operatorLookup?.Invoke(ce);
	}

	private void WriteExpr(Expr e, int minPrec)
	{
		bool num = Prec(e) < minPrec;
		if (num)
		{
			_sb.Write("(");
		}
		WriteExprCore(e);
		if (num)
		{
			_sb.Write(")");
		}
	}

	private void WriteExprCore(Expr e)
	{
		if (_cpp && WriteExprCpp(e))
		{
			return;
		}
		if (!(e is Const c))
		{
			if (!(e is FConst f))
			{
				if (!(e is BoolConst boolConst))
				{
					if (!(e is NullConst))
					{
						if (!(e is Undef))
						{
							if (!(e is StringLit stringLit))
							{
								if (!(e is VarRef varRef))
								{
									if (!(e is Trunc trunc))
									{
										if (!(e is Ext x))
										{
											if (!(e is Bin b))
											{
												if (!(e is Un u))
												{
													if (!(e is FBin f2))
													{
														if (!(e is FUn f3))
														{
															if (!(e is Cvt c2))
															{
																if (!(e is Cmp c3))
																{
																	if (!(e is BoolAnd boolAnd))
																	{
																		if (!(e is BoolOr boolOr))
																		{
																			if (e is BoolNot boolNot)
																			{
																				if (boolNot.A is CallExpr callExpr)
																				{
																					CallTarget target = callExpr.Target;
																					if (target is ManagedTarget || target is VirtualTarget)
																					{
																						List<Expr> args = callExpr.Args;
																						if (args != null && args.Count == 2 && OperatorPrecedence(callExpr) == 9)
																						{
																							int num = ((callExpr.Target is ManagedTarget managedTarget) ? managedTarget.MethodIndex : ((VirtualTarget)callExpr.Target).MethodIndex);
																							MethodSig methodSig = _m.Sig(num);
																							WriteCoerced(callExpr.Args[0], _m.ToCs(methodSig.Params[0].Type));
																							_sb.Write((_p.Methods[num].Name == "op_Equality") ? " != " : " == ");
																							WriteCoerced(callExpr.Args[1], _m.ToCs(methodSig.Params[1].Type));
																							return;
																						}
																					}
																				}
																				_sb.Write("!");
																				WriteExpr(Boolify(boolNot.A), 14);
																			}
																			else if (!(e is Select obj))
																			{
																				if (!(e is FieldAccess fa))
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
																											if (!(e is NewWithCtor nc))
																											{
																												if (!(e is NewArray na))
																												{
																													if (!(e is IsInstOf isInstOf))
																													{
																														if (!(e is BoxOf boxOf))
																														{
																															if (!(e is UnboxOf unboxOf))
																															{
																																if (!(e is UnboxValue unboxValue))
																																{
																																	if (!(e is BoxedData boxedData))
																																	{
																																		if (!(e is ClassOf classOf))
																																		{
																																			if (!(e is TypeObjOf typeObjOf))
																																			{
																																				if (!(e is MethodInfoOf methodInfoOf))
																																				{
																																					if (!(e is MethodSpecOf))
																																					{
																																						if (!(e is FieldInfoOf))
																																						{
																																							if (!(e is StaticBase staticBase))
																																							{
																																								if (!(e is CallExpr ce))
																																								{
																																									if (!(e is MakeStruct ms))
																																									{
																																										if (!(e is StructPart sp))
																																										{
																																											if (!(e is InterfaceInvokeData interfaceInvokeData))
																																											{
																																												if (!(e is AddrOf addrOf))
																																												{
																																													if (!(e is NewValue newValue))
																																													{
																																														if (!(e is StackAddr stackAddr))
																																														{
																																															if (!(e is Load l))
																																															{
																																																if (e is Intrinsic intrinsic)
																																																{
																																																	_sb.Write(intrinsic.Name + "(");
																																																	WriteArgs(intrinsic.Args);
																																																	_sb.Write(")");
																																																}
																																																else
																																																{
																																																	_sb.Write("/* " + e.GetType().Name + " */");
																																																}
																																															}
																																															else
																																															{
																																																WriteRawLoad(l);
																																															}
																																														}
																																														else
																																														{
																																															_sb.Write("&stack[" + ((stackAddr.Offset < 0) ? ("-0x" + (-stackAddr.Offset).ToString("X")) : ("0x" + stackAddr.Offset.ToString("X"))) + "]");
																																														}
																																													}
																																													else
																																													{
																																														_sb.Write("new ");
																																														WriteType(newValue.Type);
																																														_sb.Write("(");
																																														WriteArgsTyped(newValue.Args, _m.Sig(newValue.MethodIndex, (newValue.GenericIndex >= 0) ? _ctx.Env.GenericOf(newValue.GenericIndex) : null), 0);
																																														_sb.Write(")");
																																													}
																																												}
																																												else
																																												{
																																													_sb.Write("&");
																																													WriteExpr(addrOf.Inner, 14);
																																												}
																																											}
																																											else
																																											{
																																												_sb.Write("/* interface slot */ ");
																																												WriteExpr(interfaceInvokeData.Obj, 15);
																																											}
																																										}
																																										else
																																										{
																																											WritePart(sp);
																																										}
																																									}
																																									else
																																									{
																																										WriteMakeStruct(ms);
																																									}
																																								}
																																								else
																																								{
																																									WriteCall(ce);
																																								}
																																							}
																																							else
																																							{
																																								WriteTypeIndex(staticBase.TypeIndex);
																																								_sb.Write(".<statics>");
																																							}
																																						}
																																						else
																																						{
																																							_sb.Write("/* field */ null");
																																						}
																																					}
																																					else
																																					{
																																						_sb.Write("/* generic method */ null");
																																					}
																																				}
																																				else
																																				{
																																					_sb.Write("/* method */ ");
																																					_sb.Ref(_p.Methods[methodInfoOf.MethodIndex].Name, RefKind.Method, methodInfoOf.MethodIndex);
																																				}
																																			}
																																			else
																																			{
																																				_sb.Write("typeof(");
																																				WriteTypeIndex(typeObjOf.TypeIndex);
																																				_sb.Write(")");
																																			}
																																		}
																																		else
																																		{
																																			_sb.Write("typeof(");
																																			WriteTypeIndex(classOf.TypeIndex);
																																			_sb.Write(")");
																																		}
																																	}
																																	else
																																	{
																																		_sb.Write("unbox(");
																																		WriteExpr(boxedData.Obj, 0);
																																		_sb.Write(")");
																																	}
																																}
																																else
																																{
																																	SourceBuilder sb = _sb;
																																	string text = ((!unboxValue.IsFloat) ? (unboxValue.Bytes switch
																																	{
																																		1 => unboxValue.Signed ? "sbyte" : "byte", 
																																		2 => unboxValue.Signed ? "short" : "ushort", 
																																		4 => unboxValue.Signed ? "int" : "uint", 
																																		_ => unboxValue.Signed ? "long" : "ulong", 
																																	}) : ((unboxValue.Bytes == 8) ? "double" : "float"));
																																	sb.Write("(" + text + ")");
																																	WriteExpr(unboxValue.Obj, 14);
																																}
																															}
																															else
																															{
																																_sb.Write("(unbox)");
																																WriteExpr(unboxOf.Obj, 14);
																															}
																														}
																														else
																														{
																															_sb.Write("(object)");
																															WriteExpr(boxOf.Value, 14);
																														}
																													}
																													else
																													{
																														WriteExpr(isInstOf.Obj, 11);
																														_sb.Write(isInstOf.Throwing ? " /* cast to */ " : " as ");
																														WriteTypeIndex(isInstOf.TypeIndex);
																													}
																												}
																												else
																												{
																													WriteNewArray(na);
																												}
																											}
																											else
																											{
																												WriteNew(nc);
																											}
																										}
																										else
																										{
																											_sb.Write("new ");
																											WriteTypeIndex(newObject.TypeIndex);
																											_sb.Write("()");
																										}
																									}
																									else
																									{
																										WriteExpr(stringChar.Str, 15);
																										_sb.Write("[");
																										WriteExpr(Simplify.Fold(stringChar.Index), 0);
																										_sb.Write("]");
																									}
																								}
																								else
																								{
																									WriteExpr(stringLength.Str, 15);
																									_sb.Write(".Length");
																								}
																							}
																							else
																							{
																								WriteExpr(arrayLength.Array, 15);
																								_sb.Write(".Length");
																							}
																						}
																						else
																						{
																							WriteExpr(arrayElem.Array, 15);
																							_sb.Write("[");
																							WriteExpr(Simplify.Fold(arrayElem.Index), 0);
																							_sb.Write("]");
																						}
																					}
																					else
																					{
																						int num2 = _p.Index.FieldOwner(staticFieldAccess.FieldIndex);
																						if (num2 >= 0)
																						{
																							WriteTypeRef(_m.ClassType(num2).Ref);
																							_sb.Write(".");
																						}
																						_sb.Ref(FieldName(staticFieldAccess.FieldIndex), RefKind.Field, staticFieldAccess.FieldIndex);
																					}
																				}
																				else
																				{
																					WriteFieldAccess(fa);
																				}
																			}
																			else
																			{
																				WriteExpr(Boolify(obj.Cond), 4);
																				_sb.Write(" ? ");
																				WriteExpr(obj.IfTrue, 4);
																				_sb.Write(" : ");
																				WriteExpr(obj.IfFalse, 3);
																			}
																		}
																		else
																		{
																			WriteExpr(Boolify(boolOr.A), 4);
																			_sb.Write(" || ");
																			WriteExpr(Boolify(boolOr.B), 5);
																		}
																	}
																	else
																	{
																		WriteExpr(Boolify(boolAnd.A), 5);
																		_sb.Write(" && ");
																		WriteExpr(Boolify(boolAnd.B), 6);
																	}
																}
																else
																{
																	WriteCmp(c3);
																}
															}
															else
															{
																WriteCvt(c2);
															}
														}
														else
														{
															WriteFUn(f3);
														}
													}
													else
													{
														WriteFBin(f2);
													}
												}
												else
												{
													WriteUn(u);
												}
											}
											else
											{
												WriteBin(b);
											}
										}
										else
										{
											WriteExtended(x);
										}
									}
									else
									{
										WriteNarrow(trunc.A, trunc.Width);
									}
								}
								else
								{
									_sb.Write(_names.TryGetValue(varRef.Var, out string value) ? value : varRef.Var.ToString());
								}
							}
							else
							{
								_sb.Write("\"" + Constants.EscapeString(stringLit.Value) + "\"");
							}
						}
						else
						{
							_sb.Write("default");
						}
					}
					else
					{
						_sb.Write("null");
					}
				}
				else
				{
					_sb.Write(boolConst.Value ? "true" : "false");
				}
			}
			else
			{
				_sb.Write(FormatFloat(f));
			}
		}
		else
		{
			WriteConst(c);
		}
	}

	private static string CppMath(FOp op)
	{
		return op switch
		{
			FOp.Abs => "fabsf", 
			FOp.Sqrt => "sqrtf", 
			FOp.Floor => "floorf", 
			FOp.Ceil => "ceilf", 
			FOp.Trunc => "truncf", 
			FOp.Max => "fmaxf", 
			FOp.Min => "fminf", 
			_ => "roundf", 
		};
	}

	private bool IsPointerLike(Expr e)
	{
		if (e is VarRef varRef)
		{
			Var var = varRef.Var;
			if (var.Name == "this")
			{
				return true;
			}
		}
		CsType csType = TypeOf(e);
		if (csType.Kind != CsKind.Ref)
		{
			return csType.Kind == CsKind.Pointer;
		}
		return true;
	}

	private void WriteCppCall(CallExpr ce)
	{
		CallTarget target = ce.Target;
		if (!(target is ManagedTarget) && !(target is VirtualTarget))
		{
			if (!(target is NativeTarget nativeTarget))
			{
				if (!(target is DirectTarget directTarget))
				{
					if (target is IndirectTarget indirectTarget)
					{
						_sb.Write("((Il2CppMethodPointer)");
						WriteExpr(indirectTarget.Address, 14);
						_sb.Write(")(");
						WriteArgs(ce.Args);
						_sb.Write(")");
					}
				}
				else
				{
					_sb.Ref($"sub_{directTarget.Address:X}", RefKind.Address, 0);
					_sb.Write("(");
					WriteArgs(ce.Args);
					_sb.Write(")");
				}
			}
			else
			{
				_sb.Write(nativeTarget.Name + "(");
				WriteArgs(ce.Args);
				_sb.Write(")");
			}
			return;
		}
		int num = ((ce.Target is ManagedTarget managedTarget) ? managedTarget.MethodIndex : ((VirtualTarget)ce.Target).MethodIndex);
		MethodInfo methodInfo = _p.Methods[num];
		MethodSig methodSig = _m.Sig(num);
		if (ce.Target is VirtualTarget virtualTarget)
		{
			_sb.Write(virtualTarget.Interface ? "InterfaceInvoker<" : "VirtualInvoker<");
			_sb.Write(">::Invoke(");
			_sb.Write(methodInfo.Def.Slot.ToString(CultureInfo.InvariantCulture));
			_sb.Write(" /* ");
			_sb.Ref(_p.MethodDisplay(methodInfo), RefKind.Method, num);
			_sb.Write(" */");
			foreach (Expr arg in ce.Args)
			{
				_sb.Write(", ");
				WriteExpr(arg, 2);
			}
			_sb.Write(")");
			return;
		}
		_sb.Ref(CppNames.MethodName(_p, methodInfo), RefKind.Method, num);
		_sb.Write("(");
		int num2 = ((!methodSig.IsStatic) ? 1 : 0);
		for (int i = 0; i < ce.Args.Count; i++)
		{
			if (i > 0)
			{
				_sb.Write(", ");
			}
			int num3 = i - num2;
			if (num3 >= 0 && num3 < methodSig.Params.Length)
			{
				WriteCoerced(ce.Args[i], _m.ToCs(methodSig.Params[num3].Type));
			}
			else
			{
				WriteExpr(ce.Args[i], 2);
			}
		}
		_sb.Write((ce.Args.Count > 0) ? ", NULL)" : "NULL)");
	}

	private bool WriteExprCpp(Expr e)
	{
		if (!(e is NullConst))
		{
			if (!(e is StaticBase staticBase))
			{
				if (!(e is Undef))
				{
					if (!(e is StringLit stringLit))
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
													if (!(e is NewWithCtor newWithCtor))
													{
														if (!(e is NewArray newArray))
														{
															if (!(e is IsInstOf isInstOf))
															{
																if (!(e is BoxOf boxOf))
																{
																	if (!(e is UnboxValue unboxValue))
																	{
																		if (!(e is ClassOf classOf))
																		{
																			if (!(e is TypeObjOf typeObjOf))
																			{
																				if (!(e is MakeStruct makeStruct))
																				{
																					if (!(e is AddrOf addrOf))
																					{
																						if (!(e is NewValue newValue))
																						{
																							if (!(e is CallExpr ce))
																							{
																								if (!(e is FUn fUn))
																								{
																									if (e is FBin { Op: var op } fBin && op - 4 <= FOp.Sub)
																									{
																										_sb.Write(CppMath(fBin.Op) + "(");
																										WriteExpr(fBin.A, 0);
																										_sb.Write(", ");
																										WriteExpr(fBin.B, 0);
																										_sb.Write(")");
																										return true;
																									}
																								}
																								else if (fUn.Op != FOp.Neg)
																								{
																									_sb.Write(CppMath(fUn.Op) + "(");
																									WriteExpr(fUn.A, 0);
																									_sb.Write(")");
																									return true;
																								}
																								return false;
																							}
																							WriteCppCall(ce);
																							return true;
																						}
																						WriteType(newValue.Type);
																						_sb.Write("(");
																						WriteArgs(newValue.Args);
																						_sb.Write(")");
																						return true;
																					}
																					_sb.Write("(&");
																					WriteExpr(addrOf.Inner, 14);
																					_sb.Write(")");
																					return true;
																				}
																				WriteType(makeStruct.Type);
																				_sb.Write("(");
																				WriteArgs(makeStruct.Parts);
																				_sb.Write(")");
																				return true;
																			}
																			_sb.Write("il2cpp_codegen_type_get_object(");
																			WriteTypeIndexCpp(typeObjOf.TypeIndex, pointer: false);
																			_sb.Write("_il2cpp_TypeInfo_var)");
																			return true;
																		}
																		WriteTypeIndexCpp(classOf.TypeIndex, pointer: false);
																		_sb.Write("_il2cpp_TypeInfo_var");
																		return true;
																	}
																	_sb.Write("UnBox<");
																	SourceBuilder sb = _sb;
																	string s = ((!unboxValue.IsFloat) ? (unboxValue.Bytes switch
																	{
																		1 => unboxValue.Signed ? "int8_t" : "uint8_t", 
																		2 => unboxValue.Signed ? "int16_t" : "uint16_t", 
																		4 => unboxValue.Signed ? "int32_t" : "uint32_t", 
																		_ => unboxValue.Signed ? "int64_t" : "uint64_t", 
																	}) : ((unboxValue.Bytes == 8) ? "double" : "float"));
																	sb.Write(s);
																	_sb.Write(">(");
																	WriteExpr(unboxValue.Obj, 0);
																	_sb.Write(")");
																	return true;
																}
																_sb.Write("Box(");
																WriteExpr(boxOf.Value, 2);
																_sb.Write(")");
																return true;
															}
															_sb.Write(isInstOf.Throwing ? "Castclass(" : "IsInst(");
															WriteExpr(isInstOf.Obj, 2);
															_sb.Write(", ");
															WriteTypeIndexCpp(isInstOf.TypeIndex, pointer: false);
															_sb.Write("_il2cpp_TypeInfo_var)");
															return true;
														}
														TypeRef typeRef = _p.TypeTable.Get(newArray.ElementTypeIndex);
														_sb.Write("SZArrayNew<");
														TypeRef element = typeRef.Element;
														if (element != null)
														{
															CppNames.WriteType(_sb, _p, element);
														}
														else
														{
															_sb.Write("RuntimeObject*");
														}
														_sb.Write(">(");
														WriteExpr(Simplify.Fold(newArray.Length), 0);
														_sb.Write(")");
														return true;
													}
													MethodInfo m = _p.Methods[newWithCtor.MethodIndex];
													MethodSig methodSig = _m.Sig(newWithCtor.MethodIndex);
													_sb.Write("il2cpp_new<");
													WriteTypeIndexCpp(newWithCtor.TypeIndex, pointer: false);
													_sb.Write(">(");
													_sb.Ref(CppNames.MethodName(_p, m), RefKind.Method, newWithCtor.MethodIndex);
													foreach (var (e2, num) in newWithCtor.Args.Select((Expr a, int i) => (a: a, i: i)))
													{
														_sb.Write(", ");
														if (num < methodSig.Params.Length)
														{
															WriteCoerced(e2, _m.ToCs(methodSig.Params[num].Type));
														}
														else
														{
															WriteExpr(e2, 2);
														}
													}
													_sb.Write(")");
													return true;
												}
												_sb.Write("il2cpp_new<");
												WriteTypeIndexCpp(newObject.TypeIndex, pointer: false);
												_sb.Write(">()");
												return true;
											}
											WriteExpr(stringChar.Str, 15);
											_sb.Write("->chars[");
											WriteExpr(Simplify.Fold(stringChar.Index), 0);
											_sb.Write("]");
											return true;
										}
										WriteExpr(stringLength.Str, 15);
										_sb.Write("->length");
										return true;
									}
									WriteExpr(arrayLength.Array, 15);
									_sb.Write("->max_length");
									return true;
								}
								WriteExpr(arrayElem.Array, 15);
								_sb.Write("->GetAt(");
								WriteExpr(Simplify.Fold(arrayElem.Index), 0);
								_sb.Write(")");
								return true;
							}
							int num2 = _p.Index.FieldOwner(staticFieldAccess.FieldIndex);
							string text = ((num2 >= 0) ? CppNames.TypeBase(_p, num2) : "Unknown");
							_sb.Write("((");
							_sb.Ref(text + "_StaticFields", RefKind.Type, Math.Max(num2, 0));
							_sb.Write("*)il2cpp_codegen_static_fields_for(" + text + "_il2cpp_TypeInfo_var))->");
							_sb.Ref(CppNames.FieldName(FieldName(staticFieldAccess.FieldIndex)), RefKind.Field, staticFieldAccess.FieldIndex);
							return true;
						}
						WriteExpr(fieldAccess.Object, 15);
						_sb.Write(IsPointerLike(fieldAccess.Object) ? "->" : ".");
						_sb.Ref(CppNames.FieldName(FieldName(fieldAccess.FieldIndex)), RefKind.Field, fieldAccess.FieldIndex);
						return true;
					}
					_sb.Write("il2cpp_string(\"" + Constants.EscapeString(stringLit.Value) + "\")");
					return true;
				}
				_sb.Write("0 /* undefined */");
				return true;
			}
			_sb.Write("il2cpp_codegen_static_fields_for(");
			WriteTypeIndexCpp(staticBase.TypeIndex, pointer: false);
			_sb.Write("_il2cpp_TypeInfo_var)");
			return true;
		}
		_sb.Write("NULL");
		return true;
	}

	private void WriteTypeIndexCpp(int typeIndex, bool pointer)
	{
		CppNames.WriteType(_sb, _p, _p.TypeTable.Get(typeIndex), pointer);
	}

	private void WriteConst(Const c)
	{
		long num = c.Width switch
		{
			32 => (int)c.Value, 
			16 => (short)c.Value, 
			8 => (sbyte)c.Value, 
			_ => c.Value, 
		};
		if (c.Width == 8 || c.Width == 16)
		{
			num = c.Value;
		}
		if (num >= -9999 && num <= 9999)
		{
			_sb.Write(num.ToString(CultureInfo.InvariantCulture));
		}
		else if (num < 0 && num >= int.MinValue)
		{
			_sb.Write(num.ToString(CultureInfo.InvariantCulture));
		}
		else
		{
			_sb.Write("0x" + num.ToString("X", CultureInfo.InvariantCulture) + ((c.Width == 64 && num > int.MaxValue) ? "L" : ""));
		}
	}

	private static string FormatFloat(FConst f)
	{
		double value = f.Value;
		if (double.IsNaN(value))
		{
			if (!f.IsDouble)
			{
				return "float.NaN";
			}
			return "double.NaN";
		}
		if (double.IsPositiveInfinity(value))
		{
			if (!f.IsDouble)
			{
				return "float.PositiveInfinity";
			}
			return "double.PositiveInfinity";
		}
		if (double.IsNegativeInfinity(value))
		{
			if (!f.IsDouble)
			{
				return "float.NegativeInfinity";
			}
			return "double.NegativeInfinity";
		}
		string text = (f.IsDouble ? value.ToString("R", CultureInfo.InvariantCulture) : ((float)value).ToString("R", CultureInfo.InvariantCulture));
		if (!f.IsDouble)
		{
			return text + "f";
		}
		return text;
	}

	private void WriteNarrow(Expr inner, int width)
	{
		string text = width switch
		{
			32 => "int", 
			16 => "short", 
			8 => "byte", 
			_ => "long", 
		};
		CsType csType = TypeOf(inner);
		if (csType.IsInteger && csType.Bits == width)
		{
			WriteExpr(inner, 14);
			return;
		}
		if (csType.Kind == CsKind.Struct)
		{
			WriteExpr(inner, 14);
			return;
		}
		if (csType.Kind == CsKind.Bool && width <= 32)
		{
			WriteExpr(inner, 14);
			return;
		}
		if (csType.IsFloating)
		{
			WriteExpr(inner, 14);
			return;
		}
		_sb.Write("(" + text + ")");
		WriteExpr(inner, 14);
	}

	private void WriteExtended(Ext x)
	{
		CsType csType = TypeOf(x.A);
		if ((csType.IsInteger && csType.Bits == x.FromBits) || csType.Kind == CsKind.Bool)
		{
			WriteExpr(x.A, 14);
			return;
		}
		bool signed = x.Signed;
		int fromBits = x.FromBits;
		string text;
		if (signed)
		{
			if (fromBits != 8)
			{
				if (fromBits != 16)
				{
					if (fromBits != 32)
					{
						goto IL_008d;
					}
					text = "int";
				}
				else
				{
					text = "short";
				}
			}
			else
			{
				text = "sbyte";
			}
		}
		else if (fromBits != 8)
		{
			if (fromBits != 16)
			{
				goto IL_008d;
			}
			text = "ushort";
		}
		else
		{
			text = "byte";
		}
		goto IL_0093;
		IL_0093:
		string text2 = text;
		_sb.Write("(" + text2 + ")");
		WriteExpr(x.A, 14);
		return;
		IL_008d:
		text = "uint";
		goto IL_0093;
	}

	private string OpText(BinOp op)
	{
		switch (op)
		{
		case BinOp.Add:
			return "+";
		case BinOp.Sub:
			return "-";
		case BinOp.Mul:
			return "*";
		case BinOp.SDiv:
		case BinOp.UDiv:
			return "/";
		case BinOp.And:
			return "&";
		case BinOp.Or:
			return "|";
		case BinOp.Xor:
			return "^";
		case BinOp.Shl:
			return "<<";
		case BinOp.LShr:
		case BinOp.AShr:
			return ">>";
		default:
			return "?";
		}
	}

	private void WriteBin(Bin b)
	{
		BinOp op = b.Op;
		if (op - 11 <= BinOp.Mul)
		{
			_sb.Write((b.Op == BinOp.Ror) ? "RotateRight(" : ((b.Op == BinOp.SMulH) ? "MulHigh(" : "MulHighUnsigned("));
			WriteExpr(b.A, 0);
			_sb.Write(", ");
			WriteExpr(b.B, 0);
			_sb.Write(")");
			return;
		}
		int num = Prec(b);
		op = b.Op;
		bool flag = ((op == BinOp.UDiv || op == BinOp.LShr) ? true : false);
		bool unsigned = flag;
		if (b.Op == BinOp.Add && b.B is Const obj && obj.Value < 0 && obj.Width == 64)
		{
			WriteExpr(b.A, num);
			_sb.Write(" - ");
			_sb.Write((-obj.Value).ToString(CultureInfo.InvariantCulture));
		}
		else
		{
			Operand(b.A, num);
			_sb.Write(" " + OpText(b.Op) + " ");
			Operand(b.B, num + 1);
		}
		void Operand(Expr x, int minPrec)
		{
			if (unsigned && (!TypeOf(x).IsInteger || TypeOf(x).Signed))
			{
				_sb.Write((b.Width == 32) ? "(uint)" : "(ulong)");
				WriteExpr(x, 14);
			}
			else
			{
				WriteExpr(x, minPrec);
			}
		}
	}

	private void WriteUn(Un u)
	{
		switch (u.Op)
		{
		case UnOp.Neg:
			_sb.Write("-");
			WriteExpr(u.A, 14);
			break;
		case UnOp.Not:
			_sb.Write("~");
			WriteExpr(u.A, 14);
			break;
		default:
			_sb.Write(u.Op.ToString() + "(");
			WriteExpr(u.A, 0);
			_sb.Write(")");
			break;
		}
	}

	private void WriteFBin(FBin f)
	{
		FOp op = f.Op;
		if (op - 4 <= FOp.Sub)
		{
			_sb.Write((f.Op == FOp.Max) ? "Math.Max(" : "Math.Min(");
			WriteExpr(f.A, 0);
			_sb.Write(", ");
			WriteExpr(f.B, 0);
			_sb.Write(")");
		}
		else
		{
			int num = Prec(f);
			string text = f.Op switch
			{
				FOp.Add => "+", 
				FOp.Sub => "-", 
				FOp.Mul => "*", 
				_ => "/", 
			};
			WriteExpr(f.A, num);
			_sb.Write(" " + text + " ");
			WriteExpr(f.B, num + 1);
		}
	}

	private void WriteFUn(FUn f)
	{
		switch (f.Op)
		{
		case FOp.Neg:
			_sb.Write("-");
			WriteExpr(f.A, 14);
			break;
		case FOp.Abs:
			_sb.Write("Math.Abs(");
			WriteExpr(f.A, 0);
			_sb.Write(")");
			break;
		case FOp.Sqrt:
			_sb.Write("Math.Sqrt(");
			WriteExpr(f.A, 0);
			_sb.Write(")");
			break;
		case FOp.Floor:
			_sb.Write("Math.Floor(");
			WriteExpr(f.A, 0);
			_sb.Write(")");
			break;
		case FOp.Ceil:
			_sb.Write("Math.Ceiling(");
			WriteExpr(f.A, 0);
			_sb.Write(")");
			break;
		case FOp.Trunc:
			_sb.Write("Math.Truncate(");
			WriteExpr(f.A, 0);
			_sb.Write(")");
			break;
		default:
			_sb.Write("Math.Round(");
			WriteExpr(f.A, 0);
			_sb.Write(")");
			break;
		}
	}

	private void WriteCvt(Cvt c)
	{
		string text;
		switch (c.Kind)
		{
		case CvtKind.SIntToFloat:
		case CvtKind.UIntToFloat:
			text = ((c.ToBits == 64) ? "double" : "float");
			break;
		case CvtKind.FloatToSInt:
			text = ((c.ToBits == 64) ? "long" : "int");
			break;
		case CvtKind.FloatToUInt:
			text = ((c.ToBits == 64) ? "ulong" : "uint");
			break;
		case CvtKind.FloatToFloat:
			text = ((c.ToBits == 64) ? "double" : "float");
			break;
		case CvtKind.BitsToFloat:
			text = ((c.ToBits == 64) ? "BitConverter.Int64BitsToDouble" : "BitConverter.Int32BitsToSingle");
			break;
		default:
			text = ((c.FromBits == 64) ? "BitConverter.DoubleToInt64Bits" : "BitConverter.SingleToInt32Bits");
			break;
		}
		string text2 = text;
		CvtKind kind = c.Kind;
		if (kind - 5 <= CvtKind.UIntToFloat)
		{
			_sb.Write(text2 + "(");
			WriteExpr(c.A, 0);
			_sb.Write(")");
		}
		else
		{
			_sb.Write("(" + text2 + ")");
			WriteExpr(c.A, 14);
		}
	}

	private void WriteCmp(Cmp c)
	{
		BodyEmitter bodyEmitter = this;
		Cmp c2 = c;
		if (c2.Cc == Cc.Vs)
		{
			_sb.Write("float.IsNaN(");
			WriteExpr(c2.A, 0);
			_sb.Write(") || float.IsNaN(");
			WriteExpr(c2.B, 0);
			_sb.Write(")");
			return;
		}
		Cc cc = c2.Cc;
		bool flag = ((cc - 2 <= Cc.Ne || cc - 8 <= Cc.Ne) ? true : false);
		bool unsigned = flag;
		string text;
		switch (c2.Cc)
		{
		case Cc.Eq:
			text = "==";
			break;
		case Cc.Ne:
			text = "!=";
			break;
		case Cc.Hs:
		case Cc.Ge:
			text = ">=";
			break;
		case Cc.Lo:
		case Cc.Lt:
			text = "<";
			break;
		case Cc.Hi:
		case Cc.Gt:
			text = ">";
			break;
		case Cc.Ls:
		case Cc.Le:
			text = "<=";
			break;
		default:
			text = "==";
			break;
		}
		string text2 = text;
		int prec = Prec(c2);
		CsType csType = ((c2.B is Const) ? TypeOf(c2.A) : TypeOf(c2.B));
		Operand(c2.A);
		_sb.Write(" " + text2 + " ");
		if (c2.B is Const && !c2.IsFloat && !unsigned)
		{
			if (csType.Kind != CsKind.Ref)
			{
				if (csType.Kind != CsKind.Int)
				{
					goto IL_0217;
				}
				if (!(csType.Name == "char"))
				{
					TypeRef typeRef = csType.Ref;
					if (typeRef == null || typeRef.TypeDef < 0)
					{
						goto IL_0217;
					}
				}
			}
			WriteCoerced(c2.B, csType);
			return;
		}
		goto IL_0217;
		IL_0217:
		Operand(c2.B);
		void Operand(Expr x)
		{
			CsType csType2 = TypeOf(x);
			if (unsigned && !c2.IsFloat && (!csType2.IsInteger || csType2.Signed) && !(x is Const))
			{
				_sb.Write((c2.Width == 32) ? "(uint)" : "(ulong)");
				WriteExpr(x, 14);
			}
			else if (unsigned && x is Const obj)
			{
				_sb.Write(((ulong)obj.Value & Simplify.MaskOf(c2.Width)).ToString(CultureInfo.InvariantCulture));
			}
			else
			{
				WriteExpr(x, prec + 1);
			}
		}
	}

	private void WriteRawLoad(Load l)
	{
		string text;
		if (l.IsFloat)
		{
			text = ((l.Bytes == 8) ? "double" : "float");
		}
		else
		{
			string text2 = ((!l.Signed) ? (l.Bytes switch
			{
				1 => "byte", 
				2 => "ushort", 
				4 => "uint", 
				_ => "ulong", 
			}) : (l.Bytes switch
			{
				1 => "sbyte", 
				2 => "short", 
				4 => "int", 
				_ => "long", 
			}));
			text = text2;
		}
		string text3 = text;
		_sb.Write("*(" + text3 + "*)(");
		WriteExpr(l.Addr, 0);
		_sb.Write(")");
	}

	private string FieldName(int fieldIndex)
	{
		return _p.FieldDisplayName(fieldIndex);
	}

	private void WriteFieldAccess(FieldAccess fa)
	{
		WriteExpr(fa.Object, 15);
		_sb.Write(".");
		_sb.Ref(FieldName(fa.FieldIndex), RefKind.Field, fa.FieldIndex);
	}

	private void WriteTypeIndex(int typeIndex)
	{
		TypeRef t = _p.TypeTable.Get(typeIndex);
		WriteTypeRef(t);
	}

	private bool IsDelegateDef(int typeDef)
	{
		return _m.Ancestors(typeDef).Any((int t) => _m.IsSystemType(t, "MulticastDelegate"));
	}

	private void WriteNew(NewWithCtor nc)
	{
		_sb.Write("new ");
		WriteTypeIndex(nc.TypeIndex);
		_sb.Write("(");
		Expr expr;
		MethodInfo methodInfo;
		bool flag;
		if (nc.Args.Count == 2 && nc.Args[1] is MethodInfoOf methodInfoOf)
		{
			TypeRef typeRef = _p.TypeTable.Get(nc.TypeIndex);
			if (typeRef != null && typeRef.TypeDef >= 0 && IsDelegateDef(typeRef.TypeDef))
			{
				expr = nc.Args[0];
				methodInfo = _p.Methods[methodInfoOf.MethodIndex];
				if (expr is Const obj)
				{
					if (obj.Value == 0L)
					{
						goto IL_00d1;
					}
				}
				else if (expr is NullConst)
				{
					goto IL_00d1;
				}
				flag = false;
				goto IL_00d9;
			}
		}
		MethodSig sig = _m.Sig(nc.MethodIndex);
		WriteArgsTyped(nc.Args, sig, 0);
		_sb.Write(")");
		return;
		IL_00d1:
		flag = true;
		goto IL_00d9;
		IL_00d9:
		if (flag)
		{
			WriteTypeRef(_m.ClassType(methodInfo.TypeIndex).Ref);
		}
		else
		{
			WriteExpr(expr, 15);
		}
		_sb.Write(".");
		_sb.Ref(methodInfo.Name, RefKind.Method, methodInfoOf.MethodIndex);
		_sb.Write(")");
	}

	private void WriteNewArray(NewArray na)
	{
		TypeRef typeRef = _p.TypeTable.Get(na.ElementTypeIndex);
		_sb.Write("new ");
		TypeRef element = typeRef.Element;
		if (element != null)
		{
			WriteTypeRef(element);
		}
		else
		{
			_sb.Write("object");
		}
		_sb.Write("[");
		WriteExpr(Simplify.Fold(na.Length), 0);
		_sb.Write("]");
	}

	private void WriteArgs(IReadOnlyList<Expr> args)
	{
		for (int i = 0; i < args.Count; i++)
		{
			if (i > 0)
			{
				_sb.Write(", ");
			}
			WriteExpr(args[i], 2);
		}
	}

	private void WriteArgsTyped(IReadOnlyList<Expr> args, MethodSig sig, int firstParam)
	{
		for (int i = 0; i < args.Count; i++)
		{
			if (i > 0)
			{
				_sb.Write(", ");
			}
			int num = i + firstParam;
			if (num < sig.Params.Length)
			{
				ParamSig paramSig = sig.Params[num];
				if (paramSig.ByRef)
				{
					_sb.Write(paramSig.IsOut ? "out " : "ref ");
					WriteExpr(StripAddress(args[i]), 2);
				}
				else
				{
					WriteCoerced(args[i], _m.ToCs(paramSig.Type));
				}
			}
			else
			{
				WriteExpr(args[i], 2);
			}
		}
	}

	private static Expr StripAddress(Expr e)
	{
		if (!(e is AddrOf addrOf))
		{
			return e;
		}
		return addrOf.Inner;
	}

	private void WriteMakeStruct(MakeStruct ms)
	{
		_sb.Write("new ");
		if (ms.Type.Ref != null)
		{
			WriteType(ms.Type);
		}
		else
		{
			_sb.Write(ms.Type.Name);
		}
		_sb.Write("(");
		WriteArgs(ms.Parts);
		_sb.Write(")");
	}

	private void WritePart(StructPart sp)
	{
		WriteExpr(sp.Struct, 15);
		_sb.Write(".");
		CsType csType = TypeOf(sp.Struct);
		string s = "part" + sp.Index;
		TypeRef typeRef = csType.Ref;
		if (typeRef != null && typeRef.TypeDef >= 0)
		{
			List<(string, int)> list = new List<(string, int)>();
			FlattenMembers(typeRef.TypeDef, "", list, 0);
			if (sp.Index < list.Count)
			{
				s = list[sp.Index].Item1;
			}
		}
		_sb.Write(s);
	}

	private void FlattenMembers(int typeDef, string prefix, List<(string, int)> names, int depth)
	{
		if (depth > 3)
		{
			return;
		}
		TypeDef typeDef2 = _p.Meta.Types[typeDef];
		for (int i = 0; i < typeDef2.FieldCount; i++)
		{
			int num = typeDef2.FieldStart + i;
			if ((_p.FieldAttributes(num) & 0x50) == 0)
			{
				TypeRef typeRef = _p.TypeTable.Get(_p.Meta.Fields[num].TypeIndex);
				string text = prefix + _p.FieldDisplayName(num);
				if (typeRef.Code == 17 && typeRef.TypeDef >= 0 && !_p.Types[typeRef.TypeDef].IsEnum)
				{
					FlattenMembers(typeRef.TypeDef, text + ".", names, depth + 1);
				}
				else
				{
					names.Add((text, num));
				}
			}
		}
	}

	private void WriteCall(CallExpr ce)
	{
		CallTarget target = ce.Target;
		if (!(target is ManagedTarget managedTarget))
		{
			if (!(target is VirtualTarget virtualTarget))
			{
				if (!(target is NativeTarget nativeTarget))
				{
					if (!(target is DirectTarget directTarget))
					{
						if (!(target is IndirectTarget indirectTarget))
						{
							return;
						}
						_sb.Write("CallIndirect(");
						WriteExpr(indirectTarget.Address, 0);
						foreach (Expr arg in ce.Args)
						{
							_sb.Write(", ");
							WriteExpr(arg, 2);
						}
						_sb.Write(")");
					}
					else
					{
						_sb.Ref($"sub_{directTarget.Address:X}", RefKind.Address, 0);
						_sb.Write("(");
						WriteArgs(ce.Args);
						_sb.Write(")");
					}
				}
				else
				{
					_sb.Write(nativeTarget.Name + "(");
					WriteArgs(ce.Args);
					_sb.Write(")");
				}
			}
			else
			{
				WriteManagedCall(ce, virtualTarget.MethodIndex, -1);
			}
		}
		else
		{
			WriteManagedCall(ce, managedTarget.MethodIndex, managedTarget.GenericIndex);
		}
	}

	private void WriteManagedCall(CallExpr ce, int methodIndex, int genericIndex)
	{
		MethodInfo obj = _p.Methods[methodIndex];
		GenericMethodInfo genericMethodInfo = ((genericIndex >= 0) ? _ctx.Env.GenericOf(genericIndex) : null);
		MethodSig methodSig = _m.Sig(methodIndex, genericMethodInfo);
		string name = obj.Name;
		List<Expr> args = ce.Args;
		int count = 0;
		if (name == "Invoke" && !methodSig.IsStatic && args.Count >= 1 && IsDelegateDef(methodSig.DeclaringType))
		{
			MethodSig sig = _m.SigInstantiated(methodIndex, TypeOf(args[0]).Ref?.Args ?? Array.Empty<TypeRef>());
			WriteExpr(StripAddress(args[0]), 15);
			_sb.Write("(");
			WriteArgsTyped(args.Skip(1).ToList(), sig, 0);
			_sb.Write(")");
			return;
		}
		if (name == "GetTypeFromHandle" && args.Count == 1 && args[0] is TypeObjOf typeObjOf)
		{
			_sb.Write("typeof(");
			WriteTypeIndex(typeObjOf.TypeIndex);
			_sb.Write(")");
			return;
		}
		if (!methodSig.IsStatic && args.Count == 1 && name.StartsWith("get_", StringComparison.Ordinal) && methodSig.Params.Length == 0)
		{
			WriteExpr(StripAddress(args[0]), 15);
			_sb.Write(".");
			_sb.Ref(name.Substring(4), RefKind.Method, methodIndex);
			return;
		}
		if (methodSig.IsStatic && args.Count == 0 && name.StartsWith("get_", StringComparison.Ordinal))
		{
			WriteTypeRef(_m.ClassType(methodSig.DeclaringType).Ref);
			_sb.Write(".");
			_sb.Ref(name.Substring(4), RefKind.Method, methodIndex);
			return;
		}
		if (!methodSig.IsStatic && args.Count == 2 && name == "get_Item")
		{
			WriteExpr(StripAddress(args[0]), 15);
			_sb.Write("[");
			WriteExpr(args[1], 0);
			_sb.Write("]");
			return;
		}
		if (methodSig.IsStatic && args.Count == 2 && methodSig.Params.Length == 2)
		{
			string text = BinaryOperator(name);
			if (text != null)
			{
				WriteCoerced(args[0], _m.ToCs(methodSig.Params[0].Type));
				_sb.Write(" " + text + " ");
				WriteCoerced(args[1], _m.ToCs(methodSig.Params[1].Type));
				return;
			}
		}
		if (name == ".ctor")
		{
			_sb.Write((methodSig.DeclaringType == _ctx.Sig.DeclaringType) ? "this" : "base");
			_sb.Write("(");
			WriteArgsTyped(args.Skip(1).ToList(), methodSig, 0);
			_sb.Write(")");
			return;
		}
		if (methodSig.IsStatic || args.Count == 0)
		{
			WriteTypeRef(_m.ClassType(methodSig.DeclaringType).Ref);
			_sb.Write(".");
		}
		else
		{
			WriteExpr(StripAddress(args[0]), 15);
			_sb.Write(".");
			count = 1;
		}
		_sb.Ref(name, RefKind.Method, methodIndex);
		if (genericMethodInfo != null)
		{
			TypeRef[] methodArgs = genericMethodInfo.MethodArgs;
			if (methodArgs != null && methodArgs.Length > 0)
			{
				_sb.Write("<");
				for (int i = 0; i < genericMethodInfo.MethodArgs.Length; i++)
				{
					if (i > 0)
					{
						_sb.Write(", ");
					}
					WriteTypeRef(genericMethodInfo.MethodArgs[i]);
				}
				_sb.Write(">");
			}
		}
		_sb.Write("(");
		WriteArgsTyped(args.Skip(count).ToList(), methodSig, 0);
		_sb.Write(")");
	}

	private static string? BinaryOperator(string name)
	{
		return name switch
		{
			"op_Addition" => "+", 
			"op_Subtraction" => "-", 
			"op_Multiply" => "*", 
			"op_Division" => "/", 
			"op_Equality" => "==", 
			"op_Inequality" => "!=", 
			"op_LessThan" => "<", 
			"op_GreaterThan" => ">", 
			"op_LessThanOrEqual" => "<=", 
			"op_GreaterThanOrEqual" => ">=", 
			"op_Modulus" => "%", 
			_ => null, 
		};
	}
}
