using System.Threading;

namespace CppSpy.Core.Decompiler;

public sealed class Var
{
	private static int _nextId;

	public int Id { get; }

	public RegClass Class { get; }

	public int Reg { get; }

	public int Version { get; set; }

	public int Bits { get; set; } = 64;

	public CsType Type { get; set; } = CsType.Unknown;

	public Stmt? Def { get; set; }

	public PhiNode? PhiDef { get; set; }

	public bool IsEntry
	{
		get
		{
			if (Def == null)
			{
				return PhiDef == null;
			}
			return false;
		}
	}

	public string? Name { get; set; }

	public bool IsArch => Version < 0;

	public bool IsMutable { get; set; }

	public Var(RegClass cls, int reg, int version = -1)
	{
		Class = cls;
		Reg = reg;
		Version = version;
		Id = Interlocked.Increment(ref _nextId);
	}

	public override string ToString()
	{
		return Class switch
		{
			RegClass.Int => $"{((Reg == 31) ? "sp" : ("x" + Reg))}_{Version}", 
			RegClass.Float => $"v{Reg}_{Version}", 
			RegClass.Flags => $"flags_{Version}", 
			_ => $"stk{((Reg < 0) ? ("m" + -Reg) : Reg.ToString())}_{Version}", 
		};
	}
}
