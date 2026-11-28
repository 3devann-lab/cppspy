using System;
using System.Buffers.Binary;

namespace CppSpy.Core.Il2Cpp;

internal sealed class MetaCursor
{
	private readonly byte[] _d;

	public int Pos;

	public MetaCursor(byte[] d, int pos)
	{
		_d = d;
		Pos = pos;
	}

	public int I32()
	{
		int result = BinaryPrimitives.ReadInt32LittleEndian(_d.AsSpan(Pos));
		Pos += 4;
		return result;
	}

	public uint U32()
	{
		uint result = BinaryPrimitives.ReadUInt32LittleEndian(_d.AsSpan(Pos));
		Pos += 4;
		return result;
	}

	public short I16()
	{
		short result = BinaryPrimitives.ReadInt16LittleEndian(_d.AsSpan(Pos));
		Pos += 2;
		return result;
	}

	public ushort U16()
	{
		ushort result = BinaryPrimitives.ReadUInt16LittleEndian(_d.AsSpan(Pos));
		Pos += 2;
		return result;
	}

	public ulong U64()
	{
		ulong result = BinaryPrimitives.ReadUInt64LittleEndian(_d.AsSpan(Pos));
		Pos += 8;
		return result;
	}

	public byte U8()
	{
		return _d[Pos++];
	}

	public int Idx(int width)
	{
		if (width != 2)
		{
			return I32();
		}
		return I16();
	}
}
