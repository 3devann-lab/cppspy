using System.Collections.Generic;

namespace CppSpy.Core.Il2Cpp;

public sealed class SourceDoc
{
	public required string Text { get; init; }

	public required IReadOnlyList<CodeRef> Refs { get; init; }

	public required IReadOnlyDictionary<int, int> MethodAnchors { get; init; }

	public required IReadOnlyDictionary<int, int> TypeAnchors { get; init; }

	public required IReadOnlyDictionary<int, int> FieldAnchors { get; init; }

	public CodeRef? RefAt(int offset)
	{
		int num = 0;
		int num2 = Refs.Count - 1;
		while (num <= num2)
		{
			int num3 = num + num2 >>> 1;
			CodeRef value = Refs[num3];
			if (offset < value.Start)
			{
				num2 = num3 - 1;
				continue;
			}
			if (offset >= value.Start + value.Length)
			{
				num = num3 + 1;
				continue;
			}
			return value;
		}
		return null;
	}
}
