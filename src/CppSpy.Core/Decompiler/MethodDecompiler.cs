using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class MethodDecompiler
{
	private sealed record Cached(LoweringContext? Ctx, List<Node>? Nodes, string? Error);

	private readonly ConcurrentDictionary<int, Lazy<Cached>> _cache = new ConcurrentDictionary<int, Lazy<Cached>>();

	private readonly Lazy<DecompilerEnvironment> _env;

	private readonly Lazy<MethodLifter> _lifter;

	[ThreadStatic]
	private static long _deadlineTicks;

	[ThreadStatic]
	private static int _maxBytes;

	private readonly ConcurrentDictionary<ulong, Lazy<Cached>> _nativeCache = new ConcurrentDictionary<ulong, Lazy<Cached>>();

	public int MaxBytesInTypeView { get; set; } = 12288;

	public Il2CppProgram Program { get; }

	public DecompilerEnvironment Environment => _env.Value;

	public MethodDecompiler(Il2CppProgram program)
	{
		MethodDecompiler methodDecompiler = this;
		Program = program;
		_env = new Lazy<DecompilerEnvironment>(() => new DecompilerEnvironment(program));
		_lifter = new Lazy<MethodLifter>(() => new MethodLifter(methodDecompiler._env.Value));
	}

	public void BeginDocument(TimeSpan budget, int maxBytes = 0)
	{
		_deadlineTicks = Stopwatch.GetTimestamp() + (long)(budget.TotalSeconds * (double)Stopwatch.Frequency);
		_maxBytes = ((maxBytes > 0) ? maxBytes : MaxBytesInTypeView);
	}

	public void EndDocument()
	{
		_deadlineTicks = 0L;
		_maxBytes = 0;
	}

	public void Invalidate()
	{
		_cache.Clear();
	}

	private bool OverBudget()
	{
		if (_deadlineTicks != 0L)
		{
			return Stopwatch.GetTimestamp() > _deadlineTicks;
		}
		return false;
	}

	private bool IsDelegateBoilerplate(MethodInfo m)
	{
		bool flag;
		switch (m.Name)
		{
		case ".ctor":
		case "Invoke":
		case "BeginInvoke":
		case "EndInvoke":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return Environment.Model.Ancestors(m.TypeIndex).Any((int t) => Environment.Model.IsSystemType(t, "MulticastDelegate"));
		}
		return false;
	}

	private string? AsyncStateMachineName(MethodInfo m)
	{
		TypeDef typeDef = Program.Meta.Types[m.TypeIndex];
		string value = "<" + m.Name + ">d__";
		for (int i = 0; i < typeDef.NestedTypeCount; i++)
		{
			int num = typeDef.NestedTypesStart + i;
			if (num < 0 || num >= Program.Meta.NestedTypes.Length)
			{
				break;
			}
			int num2 = Program.Meta.NestedTypes[num];
			if (num2 < 0 || num2 >= Program.Types.Length || !Program.Types[num2].RawName.StartsWith(value, StringComparison.Ordinal))
			{
				continue;
			}
			TypeDef typeDef2 = Program.Meta.Types[num2];
			for (int j = 0; j < typeDef2.InterfacesCount; j++)
			{
				int num3 = typeDef2.InterfacesStart + j;
				if (num3 < 0 || num3 >= Program.Meta.Interfaces.Length)
				{
					break;
				}
				TypeRef typeRef = Program.TypeTable.Get(Program.Meta.Interfaces[num3]);
				if (typeRef.TypeDef >= 0 && Program.Types[typeRef.TypeDef].Name == "IAsyncStateMachine")
				{
					return Program.Types[num2].RawName;
				}
			}
		}
		return null;
	}

	public bool WriteBody(MethodInfo m, SourceBuilder sb, CSharpWriter writer)
	{
		if (m.Address == 0L)
		{
			return false;
		}
		if (IsDelegateBoilerplate(m))
		{
			Stub(sb, "implemented by the runtime (delegate member)");
			return true;
		}
		string text = AsyncStateMachineName(m);
		if (text != null)
		{
			Stub(sb, "async method: the code is in " + text + ".MoveNext()");
			return true;
		}
		if (_deadlineTicks != 0)
		{
			ulong num = Program.Image.FunctionAt(m.Address)?.Size ?? 0;
			if (num > (ulong)((_maxBytes > 0) ? _maxBytes : MaxBytesInTypeView))
			{
				Stub(sb, $"method is large ({num:N0} bytes of code); open it on its own to decompile it");
				return true;
			}
			if (OverBudget() && !_cache.ContainsKey(m.Index))
			{
				Stub(sb, "decompilation time budget for this view was used up; open the method on its own");
				return true;
			}
		}
		Cached cached = Get(m.Index);
		if (cached.Ctx == null || cached.Nodes == null)
		{
			Stub(sb, "cannot decompile: " + cached.Error);
			return true;
		}
		try
		{
			new BodyEmitter(cached.Ctx, writer, sb).WriteBody(cached.Nodes);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException || ex is InvalidCastException) ? 1 : 0) != 0)
		{
			Stub(sb, "cannot write the body: " + ex.Message);
		}
		return true;
	}

	public bool WriteBodyCpp(MethodInfo m, SourceBuilder sb)
	{
		if (m.Address == 0L)
		{
			return false;
		}
		if (IsDelegateBoilerplate(m))
		{
			Stub(sb, "implemented by the runtime (delegate member)");
			return true;
		}
		string text = AsyncStateMachineName(m);
		if (text != null)
		{
			Stub(sb, "async method: the code is in " + text + ".MoveNext()");
			return true;
		}
		Cached cached = Get(m.Index);
		if (cached.Ctx == null || cached.Nodes == null)
		{
			Stub(sb, "cannot decompile: " + cached.Error);
			return true;
		}
		try
		{
			new BodyEmitter(cached.Ctx, null, sb, cpp: true).WriteBody(cached.Nodes);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException || ex is InvalidCastException) ? 1 : 0) != 0)
		{
			Stub(sb, "cannot write the body: " + ex.Message);
		}
		return true;
	}

	private static void Stub(SourceBuilder sb, string reason)
	{
		sb.Line("{");
		sb.Indent();
		sb.Line("// " + reason);
		sb.Unindent();
		sb.Line("}");
	}

	private Cached Get(int methodIndex)
	{
		return _cache.GetOrAdd(methodIndex, (int mi) => new Lazy<Cached>(() => Build(mi))).Value;
	}

	private Cached Build(int methodIndex)
	{
		try
		{
			Result<LoweringContext> result = _lifter.Value.Lower(methodIndex);
			if (!result.IsOk)
			{
				return new Cached(null, null, result.Error);
			}
			LoweringContext value = result.Value;
			if (Backend.DuplicateSmallReturns(value.Fn))
			{
				CfgEdit.Simplify(value.Fn);
				new Optimizer(value.Fn).Run();
			}
			Backend.EliminatePhis(value.Fn);
			Backend.Inline(value.Fn);
			Backend.MergeConditions(value.Fn);
			List<Node> nodes = new Structurer(value.Fn).Run();
			ForEachRecovery.Run(nodes, value);
			return new Cached(value, nodes, null);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException || ex is InvalidCastException || ex is StackOverflowException) ? 1 : 0) != 0)
		{
			return new Cached(null, null, ex.Message);
		}
	}

	public bool WriteNative(Function fn, SourceBuilder sb, CSharpWriter? writer)
	{
		return WriteNativeCore(fn, sb, writer, cpp: false);
	}

	public bool WriteNativeCpp(Function fn, SourceBuilder sb)
	{
		return WriteNativeCore(fn, sb, null, cpp: true);
	}

	private bool WriteNativeCore(Function fn, SourceBuilder sb, CSharpWriter? writer, bool cpp)
	{
		Cached value = _nativeCache.GetOrAdd(fn.Addr, (ulong _) => new Lazy<Cached>(() => BuildNative(fn))).Value;
		if (value.Ctx == null || value.Nodes == null)
		{
			sb.Line("// cannot decompile: " + value.Error);
			return false;
		}
		sb.Line("// Native function with no managed signature: the parameters are guesses from the registers it reads.");
		HashSet<Var> used = new HashSet<Var>();
		Scan(value.Nodes);
		bool flag = value.Ctx.Fn.Blocks.Any((Block b) => b.Term is Return obj && (object)obj.Value != null);
		string text = string.Join(", ", from p in value.Ctx.ParamVars.Where(used.Contains)
			select (p.Name.StartsWith('f') ? "float " : "long ") + p.Name);
		sb.Write(flag ? "long " : "void ");
		sb.Ref((fn.DisplayName.Length > 0) ? Il2CppLowering.Sanitize(fn.DisplayName) : $"sub_{fn.Addr:X}", RefKind.Address, 0);
		sb.Line("(" + text + ")");
		try
		{
			new BodyEmitter(value.Ctx, writer, sb, cpp).WriteBody(value.Nodes);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException || ex is InvalidCastException) ? 1 : 0) != 0)
		{
			Stub(sb, "cannot write the body: " + ex.Message);
		}
		return true;
		void Scan(IEnumerable<Node> nodes)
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
											if (node is ReturnNode { Value: not null } returnNode)
											{
												ExprUtil.Visit(returnNode.Value, delegate(Expr e)
												{
													if (e is VarRef varRef)
													{
														used.Add(varRef.Var);
													}
												});
											}
										}
										else
										{
											ExprUtil.Visit(switchNode.Value, delegate(Expr e)
											{
												if (e is VarRef varRef)
												{
													used.Add(varRef.Var);
												}
											});
											foreach (SwitchCase @case in switchNode.Cases)
											{
												Scan(@case.Body);
											}
											if (switchNode.Default != null)
											{
												Scan(switchNode.Default);
											}
										}
									}
									else
									{
										Scan(forNode.Init);
										ExprUtil.Visit(forNode.Cond, delegate(Expr e)
										{
											if (e is VarRef varRef)
											{
												used.Add(varRef.Var);
											}
										});
										Scan(forNode.Step);
										Scan(forNode.Body);
									}
								}
								else
								{
									ExprUtil.Visit(doWhileNode.Cond, delegate(Expr e)
									{
										if (e is VarRef varRef)
										{
											used.Add(varRef.Var);
										}
									});
									Scan(doWhileNode.Body);
								}
							}
							else
							{
								ExprUtil.Visit(forEachNode.Collection, delegate(Expr e)
								{
									if (e is VarRef varRef)
									{
										used.Add(varRef.Var);
									}
								});
								Scan(forEachNode.Body);
							}
						}
						else
						{
							if ((object)whileNode.Cond != null)
							{
								ExprUtil.Visit(whileNode.Cond, delegate(Expr e)
								{
									if (e is VarRef varRef)
									{
										used.Add(varRef.Var);
									}
								});
							}
							Scan(whileNode.Body);
						}
					}
					else
					{
						ExprUtil.Visit(ifNode.Cond, delegate(Expr e)
						{
							if (e is VarRef varRef)
							{
								used.Add(varRef.Var);
							}
						});
						Scan(ifNode.Then);
						if (ifNode.Else != null)
						{
							Scan(ifNode.Else);
						}
					}
				}
				else
				{
					foreach (Expr item in stmtNode.Stmt.Operands())
					{
						ExprUtil.Visit(item, delegate(Expr e)
						{
							if (e is VarRef varRef)
							{
								used.Add(varRef.Var);
							}
						});
					}
				}
			}
		}
	}

	private Cached BuildNative(Function fn)
	{
		try
		{
			Result<LoweringContext> result = _lifter.Value.LowerNative(fn.Addr, fn.Size);
			if (!result.IsOk)
			{
				return new Cached(null, null, result.Error);
			}
			LoweringContext? value = result.Value;
			Backend.EliminatePhis(value.Fn);
			Backend.Inline(value.Fn);
			Backend.MergeConditions(value.Fn);
			return new Cached(value, new Structurer(value.Fn).Run(), null);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException || ex is InvalidCastException) ? 1 : 0) != 0)
		{
			return new Cached(null, null, ex.Message);
		}
	}

	public string DumpIr(int methodIndex)
	{
		Result<LoweringContext> result = _lifter.Value.Lower(methodIndex);
		if (!result.IsOk)
		{
			return "// " + result.Error;
		}
		return IrPrinter.Print(result.Value.Fn);
	}
}
