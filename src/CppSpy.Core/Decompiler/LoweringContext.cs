using System.Collections.Generic;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class LoweringContext
{
	public required DecompilerEnvironment Env { get; init; }

	public required IrFunction Fn { get; init; }

	public required MethodInfo Method { get; init; }

	public required MethodSig Sig { get; init; }

	public GenericMethodInfo? Generic { get; init; }

	public bool IsNative { get; init; }

	public List<ArgSlot> Args { get; set; } = new List<ArgSlot>();

	public Dictionary<Var, CsType> Types { get; } = new Dictionary<Var, CsType>();

	public List<string> Notes { get; } = new List<string>();

	public Il2CppModel Model => Env.Model;

	public Il2CppProgram P => Env.Program;

	public BinaryImage Image => Env.Image;

	public List<Var> ParamVars { get; } = new List<Var>();

	public List<StackLocal> Locals { get; } = new List<StackLocal>();
}
