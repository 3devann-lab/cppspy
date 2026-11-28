using System;
using System.Collections.Generic;

namespace CppSpy.Core;

public sealed class RelocationTable
{
	private readonly ulong[] _offsets;

	private readonly ulong[] _values;

	private ulong[]? _byValue;

	private ulong[]? _sortedValues;

	public static readonly RelocationTable Empty = new RelocationTable(Array.Empty<ulong>(), Array.Empty<ulong>());

	public int Count => _offsets.Length;

	public RelocationTable(ulong[] offsets, ulong[] values)
	{
		if (!IsSorted(offsets))
		{
			Array.Sort(offsets, values);
		}
		_offsets = offsets;
		_values = values;
	}

	public bool TryGet(ulong slot, out ulong value)
	{
		int num = Array.BinarySearch(_offsets, slot);
		if (num < 0)
		{
			value = 0uL;
			return false;
		}
		value = _values[num];
		return true;
	}

	public IEnumerable<ulong> SlotsPointingTo(ulong target)
	{
		if (_byValue == null)
		{
			ulong[] array = (ulong[])_values.Clone();
			ulong[] array2 = (ulong[])_offsets.Clone();
			Array.Sort(array, array2);
			_sortedValues = array;
			_byValue = array2;
		}
		int i = Array.BinarySearch(_sortedValues, target);
		if (i >= 0)
		{
			while (i > 0 && _sortedValues[i - 1] == target)
			{
				i--;
			}
			for (; i < _sortedValues.Length && _sortedValues[i] == target; i++)
			{
				yield return _byValue[i];
			}
		}
	}

	private static bool IsSorted(ulong[] a)
	{
		for (int i = 1; i < a.Length; i++)
		{
			if (a[i] < a[i - 1])
			{
				return false;
			}
		}
		return true;
	}
}
