namespace CppSpy.Core.Decompiler;

public sealed class StmtNode(Stmt stmt) : Node()
{
	public Stmt Stmt { get; } = stmt;
}
