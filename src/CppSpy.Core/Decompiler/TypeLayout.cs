using System;
using System.Collections.Generic;

namespace CppSpy.Core.Decompiler;

public sealed class TypeLayout
{
	public int TypeDef { get; init; }

	public bool IsValueType { get; init; }

	public bool IsEnum { get; init; }

	public int Size { get; set; }

	public int Align { get; set; } = 1;

	public List<FieldSlot> Instance { get; } = new List<FieldSlot>();

	public List<FieldSlot> Statics { get; } = new List<FieldSlot>();

	public bool SizeKnown { get; set; } = true;

	public int HfaCount { get; set; }

	public bool HfaDouble { get; set; }

	public bool IsHfa => HfaCount > 0;

	public FieldSlot? InstanceAt(int offset)
	{
		FieldSlot result = null;
		foreach (FieldSlot item in Instance)
		{
			if (item.Offset == offset)
			{
				result = item;
			}
		}
		return result;
	}

	public FieldSlot? InstanceCovering(int offset)
	{
		FieldSlot result = null;
		foreach (FieldSlot item in Instance)
		{
			if (offset >= item.Offset && offset < item.Offset + Math.Max(item.Size, 1))
			{
				result = item;
			}
		}
		return result;
	}

	public FieldSlot? StaticAt(int offset)
	{
		foreach (FieldSlot @static in Statics)
		{
			if (@static.Offset == offset)
			{
				return @static;
			}
		}
		return null;
	}

	public FieldSlot? StaticCovering(int offset)
	{
		foreach (FieldSlot @static in Statics)
		{
			if (offset >= @static.Offset && offset < @static.Offset + Math.Max(@static.Size, 1))
			{
				return @static;
			}
		}
		return null;
	}
}
