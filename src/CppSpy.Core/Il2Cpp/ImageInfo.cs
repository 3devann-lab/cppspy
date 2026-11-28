using System;

namespace CppSpy.Core.Il2Cpp;

public sealed class ImageInfo
{
	public required int Index { get; init; }

	public required string Name { get; init; }

	public required int FirstType { get; init; }

	public required int TypeCount { get; init; }

	public CodeGenModule? Module { get; init; }

	public string ShortName
	{
		get
		{
			if (!Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
			{
				return Name;
			}
			string name = Name;
			return name.Substring(0, name.Length - 4);
		}
	}
}
