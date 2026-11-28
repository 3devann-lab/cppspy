namespace CppSpy.Core.Decompiler;

public sealed class CommentNode(string text) : Node()
{
	public string Text { get; } = text;
}
