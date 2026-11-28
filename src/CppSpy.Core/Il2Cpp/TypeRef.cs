using System;

namespace CppSpy.Core.Il2Cpp;

public sealed class TypeRef
{
	public byte Code { get; init; }

	public bool ByRef { get; init; }

	public bool Pinned { get; init; }

	public int TypeDef { get; init; } = -1;

	public TypeRef? Element { get; init; }

	public TypeRef[] Args { get; init; } = Array.Empty<TypeRef>();

	public int GenericParam { get; init; } = -1;

	public int Rank { get; init; } = 1;

	public bool IsValueType
	{
		get
		{
			if (Code != 17)
			{
				if (Code == 21)
				{
					return GenericDefIsValueType;
				}
				return false;
			}
			return true;
		}
	}

	internal bool GenericDefIsValueType { get; set; }

	public bool IsPrimitive
	{
		get
		{
			switch (Code)
			{
			case 2:
			case 3:
			case 4:
			case 5:
			case 6:
			case 7:
			case 8:
			case 9:
			case 10:
			case 11:
			case 12:
			case 13:
			case 24:
			case 25:
				return true;
			default:
				return false;
			}
		}
	}
}
