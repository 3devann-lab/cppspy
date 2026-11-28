using System.Runtime.CompilerServices;

namespace CppSpy.Core.Decompiler;

public sealed record ClassLayoutInfo(int StaticFields, int CctorFinished, int VtableStart)
{
	public static readonly ClassLayoutInfo Default = new ClassLayoutInfo(184, 224, 312);

	[CompilerGenerated]
	private ClassLayoutInfo(ClassLayoutInfo original)
	{
		StaticFields = original.StaticFields;
		CctorFinished = original.CctorFinished;
		VtableStart = original.VtableStart;
	}
}
