using System;
using System.Collections;
using System.Text;
using CppSpy.Core;

namespace CppSpy.App.ViewModels;

public sealed class HexRowList : IList, ICollection, IEnumerable
{
	public const int BytesPerRow = 16;

	private readonly BinaryImage _image;

	public int Count => (_image.Raw.Length + 16 - 1) / 16;

	public object? this[int index]
	{
		get
		{
			return Make(index);
		}
		set
		{
			throw new NotSupportedException();
		}
	}

	public bool IsReadOnly => true;

	public bool IsFixedSize => true;

	public bool IsSynchronized => false;

	public object SyncRoot => this;

	public HexRowList(BinaryImage image)
	{
		_image = image;
	}

	public int IndexOf(object? value)
	{
		if (!(value is HexRow hexRow))
		{
			return -1;
		}
		return (int)(hexRow.Offset / 16);
	}

	public bool Contains(object? value)
	{
		int num = IndexOf(value);
		if (num >= 0)
		{
			return num < Count;
		}
		return false;
	}

	private HexRow Make(int index)
	{
		byte[] raw = _image.Raw;
		int num = index * 16;
		int num2 = Math.Min(16, raw.Length - num);
		StringBuilder stringBuilder = new StringBuilder(96);
		stringBuilder.Append(num.ToString("X8")).Append("  ");
		ulong? num3 = _image.OffsetToVaddr((ulong)num);
		stringBuilder.Append((!num3.HasValue) ? "--------" : num3.GetValueOrDefault().ToString("X8")).Append("   ");
		for (int i = 0; i < 16; i++)
		{
			stringBuilder.Append((i < num2) ? raw[num + i].ToString("x2") : "  ").Append(' ');
			if (i == 7)
			{
				stringBuilder.Append(' ');
			}
		}
		stringBuilder.Append(" |");
		for (int j = 0; j < num2; j++)
		{
			byte b = raw[num + j];
			stringBuilder.Append((char)((b >= 32 && b <= 126) ? b : 46));
		}
		stringBuilder.Append('|');
		return new HexRow(num, stringBuilder.ToString());
	}

	public IEnumerator GetEnumerator()
	{
		for (int i = 0; i < Count; i++)
		{
			yield return Make(i);
		}
	}

	public void CopyTo(Array array, int index)
	{
		IEnumerator enumerator = GetEnumerator();
		try
		{
			while (enumerator.MoveNext())
			{
				object current = enumerator.Current;
				array.SetValue(current, index++);
			}
		}
		finally
		{
			IDisposable disposable = enumerator as IDisposable;
			if (disposable != null)
			{
				disposable.Dispose();
			}
		}
	}

	public int Add(object? value)
	{
		throw new NotSupportedException();
	}

	public void Clear()
	{
		throw new NotSupportedException();
	}

	public void Insert(int index, object? value)
	{
		throw new NotSupportedException();
	}

	public void Remove(object? value)
	{
		throw new NotSupportedException();
	}

	public void RemoveAt(int index)
	{
		throw new NotSupportedException();
	}
}
