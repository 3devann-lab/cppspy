using System;
using System.Collections.Generic;
using CppSpy.Core.Il2Cpp;

namespace CppSpy.Core.Decompiler;

public sealed class MethodLifter
{
	public DecompilerEnvironment Env { get; }

	public MethodLifter(DecompilerEnvironment env)
	{
		Env = env;
	}

	public Result<LoweringContext> LowerNative(ulong addr, ulong size)
	{
		if (size == 0L)
		{
			return Result<LoweringContext>.Fail("The size of this function is unknown.");
		}
		Result<IrFunction> result = DecompilerPipeline.Lower(Env.Image, addr, size, Env.NoReturn);
		if (!result.IsOk)
		{
			return Result<LoweringContext>.Fail(result.Error);
		}
		_ = Env.Program;
		MethodInfo methodInfo = new MethodInfo
		{
			Index = -1,
			TypeIndex = 0,
			Name = $"sub_{addr:X}",
			Def = default(MethodDef)
		};
		MethodSig sig = new MethodSig
		{
			MethodIndex = -1,
			Name = methodInfo.Name,
			DeclaringType = 0,
			IsStatic = true,
			Return = new TypeRef
			{
				Code = 10
			},
			Params = Array.Empty<ParamSig>()
		};
		LoweringContext loweringContext = new LoweringContext
		{
			Env = Env,
			Fn = result.Value,
			Method = methodInfo,
			Sig = sig,
			IsNative = true
		};
		try
		{
			Il2CppLowering.Run(loweringContext);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException) ? 1 : 0) != 0)
		{
			return Result<LoweringContext>.Fail("Decompilation failed: " + ex.Message);
		}
		return Result<LoweringContext>.Ok(loweringContext);
	}

	public Result<LoweringContext> Lower(int methodIndex, Func<ulong, ulong>? sizeOf = null)
	{
		Il2CppProgram program = Env.Program;
		if (methodIndex < 0 || methodIndex >= program.Methods.Length)
		{
			return Result<LoweringContext>.Fail("No such method.");
		}
		MethodInfo methodInfo = program.Methods[methodIndex];
		if (methodInfo.Address == 0L)
		{
			return Result<LoweringContext>.Fail("This method has no native code (abstract, interface or stripped).");
		}
		ulong num = sizeOf?.Invoke(methodInfo.Address) ?? Env.Image.FunctionAt(methodInfo.Address)?.Size ?? 0;
		if (num == 0L)
		{
			return Result<LoweringContext>.Fail("The size of this method's code is unknown.");
		}
		GenericMethodInfo value;
		GenericMethodInfo generic = (program.GenericByAddress.TryGetValue(methodInfo.Address, out value) ? value : null);
		Result<IrFunction> result = DecompilerPipeline.Lower(Env.Image, methodInfo.Address, num, Env.NoReturn);
		if (!result.IsOk)
		{
			return Result<LoweringContext>.Fail(result.Error);
		}
		LoweringContext loweringContext = new LoweringContext
		{
			Env = Env,
			Fn = result.Value,
			Method = methodInfo,
			Generic = generic,
			Sig = Env.Model.Sig(methodIndex, generic)
		};
		try
		{
			Il2CppLowering.Run(loweringContext);
		}
		catch (Exception ex) when (((ex is InvalidOperationException || ex is ArgumentException || ex is KeyNotFoundException || ex is IndexOutOfRangeException || ex is NullReferenceException) ? 1 : 0) != 0)
		{
			return Result<LoweringContext>.Fail("Decompilation failed: " + ((Environment.GetEnvironmentVariable("CPPSPY_DEBUG") == null) ? ex.Message : ex.ToString()));
		}
		return Result<LoweringContext>.Ok(loweringContext);
	}
}
