using System;
using System.Buffers.Binary;
using System.Text;

namespace CppSpy.Core.Il2Cpp;

public sealed class PtrReader
{
	private readonly BinaryImage _img;

	private readonly byte[] _raw;

	public BinaryImage Image => _img;

	public PtrReader(BinaryImage image)
	{
		_img = image;
		_raw = image.Raw;
	}

	public bool IsMapped(ulong addr, int len = 1)
	{
		ulong? num = _img.VaddrToOffset(addr);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			if ((ulong)((long)valueOrDefault + (long)len) <= (ulong)_raw.Length)
			{
				return _img.VaddrToOffset((ulong)((long)addr + (long)len - 1)).HasValue;
			}
		}
		return false;
	}

	public bool IsExecutable(ulong addr)
	{
		foreach (Section section in _img.Sections)
		{
			if (section.IsExec && section.IsAlloc && addr >= section.Addr && addr < section.Addr + section.Size)
			{
				return true;
			}
		}
		return false;
	}

	private int Off(ulong addr, int len)
	{
		ulong? num = _img.VaddrToOffset(addr);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			if ((ulong)((long)valueOrDefault + (long)len) <= (ulong)_raw.Length)
			{
				return (int)valueOrDefault;
			}
		}
		throw new ArgumentOutOfRangeException("addr", $"0x{addr:X} is not mapped");
	}

	public byte U8(ulong addr)
	{
		return _raw[Off(addr, 1)];
	}

	public ushort U16(ulong addr)
	{
		return BinaryPrimitives.ReadUInt16LittleEndian(_raw.AsSpan(Off(addr, 2)));
	}

	public uint U32(ulong addr)
	{
		return BinaryPrimitives.ReadUInt32LittleEndian(_raw.AsSpan(Off(addr, 4)));
	}

	public int I32(ulong addr)
	{
		return BinaryPrimitives.ReadInt32LittleEndian(_raw.AsSpan(Off(addr, 4)));
	}

	public ulong U64(ulong addr)
	{
		return BinaryPrimitives.ReadUInt64LittleEndian(_raw.AsSpan(Off(addr, 8)));
	}

	public ulong Ptr(ulong addr)
	{
		if (!_img.Relocations.TryGet(addr, out var value))
		{
			return U64(addr);
		}
		return value;
	}

	public bool TryPtr(ulong addr, out ulong value)
	{
		value = 0uL;
		if (!IsMapped(addr, 8))
		{
			return false;
		}
		value = Ptr(addr);
		return true;
	}

	public string CString(ulong addr, int max = 512)
	{
		int num = Off(addr, 1);
		int i = num;
		for (int num2 = Math.Min(_raw.Length, num + max); i < num2 && _raw[i] != 0; i++)
		{
		}
		return Encoding.UTF8.GetString(_raw, num, i - num);
	}

	public bool LooksLikeName(ulong addr, out string name)
	{
		name = "";
		if (!IsMapped(addr, 2))
		{
			return false;
		}
		name = CString(addr, 128);
		if (name.Length == 0)
		{
			return false;
		}
		string text = name;
		foreach (char c in text)
		{
			if (c < ' ' || c > '~')
			{
				return false;
			}
		}
		return true;
	}
}
