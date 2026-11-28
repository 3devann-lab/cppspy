using System;
using System.Collections.Generic;

namespace CppSpy.Core;

public sealed class XRefIndex
{
	private ulong[] _src = new ulong[1024];

	private ulong[] _dst = new ulong[1024];

	private byte[] _kind = new byte[1024];

	private int _count;

	private ulong[] _dstSorted = Array.Empty<ulong>();

	private ulong[] _srcOfDst = Array.Empty<ulong>();

	private byte[] _kindOfDst = Array.Empty<byte>();

	public int Count => _count;

	public void Add(ulong src, ulong dst, XRefKind kind)
	{
		if (_count == _src.Length)
		{
			int newSize = _src.Length * 2;
			Array.Resize(ref _src, newSize);
			Array.Resize(ref _dst, newSize);
			Array.Resize(ref _kind, newSize);
		}
		_src[_count] = src;
		_dst[_count] = dst;
		_kind[_count] = (byte)kind;
		_count++;
	}

	public void Add(XRef x)
	{
		Add(x.Src, x.Dst, x.Kind);
	}

	public void Freeze()
	{
		Array.Resize(ref _src, _count);
		Array.Resize(ref _dst, _count);
		Array.Resize(ref _kind, _count);
		bool flag = true;
		for (int i = 1; i < _count && flag; i++)
		{
			flag = _src[i] >= _src[i - 1];
		}
		if (!flag)
		{
			int[] array = new int[_count];
			for (int j = 0; j < array.Length; j++)
			{
				array[j] = j;
			}
			Array.Sort((ulong[])_src.Clone(), array);
			ulong[] array2 = new ulong[_count];
			ulong[] array3 = new ulong[_count];
			byte[] array4 = new byte[_count];
			for (int k = 0; k < _count; k++)
			{
				array2[k] = _src[array[k]];
				array3[k] = _dst[array[k]];
				array4[k] = _kind[array[k]];
			}
			ulong[] src = array2;
			ulong[] dst = array3;
			byte[] kind = array4;
			_src = src;
			_dst = dst;
			_kind = kind;
		}
		int[] array5 = new int[_count];
		for (int l = 0; l < array5.Length; l++)
		{
			array5[l] = l;
		}
		_dstSorted = (ulong[])_dst.Clone();
		Array.Sort(_dstSorted, array5);
		_srcOfDst = new ulong[_count];
		_kindOfDst = new byte[_count];
		for (int m = 0; m < _count; m++)
		{
			_srcOfDst[m] = _src[array5[m]];
			_kindOfDst[m] = _kind[array5[m]];
		}
	}

	private static int LowerBound(ulong[] a, ulong key)
	{
		int num = 0;
		int num2 = a.Length;
		while (num < num2)
		{
			int num3 = num + num2 >>> 1;
			if (a[num3] < key)
			{
				num = num3 + 1;
			}
			else
			{
				num2 = num3;
			}
		}
		return num;
	}

	public IReadOnlyList<XRef> To(ulong dst)
	{
		List<XRef> list = new List<XRef>();
		for (int i = LowerBound(_dstSorted, dst); i < _dstSorted.Length && _dstSorted[i] == dst; i++)
		{
			list.Add(new XRef(_srcOfDst[i], dst, (XRefKind)_kindOfDst[i]));
		}
		return list;
	}

	public int CountTo(ulong dst)
	{
		int num = LowerBound(_dstSorted, dst);
		int i;
		for (i = 0; num + i < _dstSorted.Length && _dstSorted[num + i] == dst; i++)
		{
		}
		return i;
	}

	public IReadOnlyList<XRef> From(ulong src)
	{
		List<XRef> list = new List<XRef>();
		for (int i = LowerBound(_src, src); i < _src.Length && _src[i] == src; i++)
		{
			list.Add(new XRef(src, _dst[i], (XRefKind)_kind[i]));
		}
		return list;
	}

	public IEnumerable<XRef> ToRange(ulong start, ulong end)
	{
		List<XRef> list = new List<XRef>();
		for (int i = LowerBound(_dstSorted, start); i < _dstSorted.Length && _dstSorted[i] < end; i++)
		{
			list.Add(new XRef(_srcOfDst[i], _dstSorted[i], (XRefKind)_kindOfDst[i]));
		}
		list.Sort((XRef a, XRef b) => a.Src.CompareTo(b.Src));
		return list;
	}

	public IEnumerable<XRef> FromRange(ulong start, ulong end)
	{
		for (int i = LowerBound(_src, start); i < _src.Length && _src[i] < end; i++)
		{
			yield return new XRef(_src[i], _dst[i], (XRefKind)_kind[i]);
		}
	}
}
