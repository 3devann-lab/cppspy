namespace CppSpy.Core.Decompiler;

public static class DecompilerPipeline
{
	public static Result<IrFunction> Lower(BinaryImage image, ulong addr, ulong size, ILiftContext? context = null)
	{
		Result<IrFunction> result = new Lifter(image, context).Lift(addr, size);
		if (!result.IsOk)
		{
			return result;
		}
		IrFunction? value = result.Value;
		StackFrame.Run(value);
		Cfg cfg = new Cfg(value);
		Ssa.Build(value, cfg);
		new Optimizer(value).Run();
		return Result<IrFunction>.Ok(value);
	}
}
