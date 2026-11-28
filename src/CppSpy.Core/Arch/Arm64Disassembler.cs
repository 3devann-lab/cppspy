using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using Gee.External.Capstone;
using Gee.External.Capstone.Arm64;

namespace CppSpy.Core.Arch;

public static class Arm64Disassembler
{
	public static IReadOnlyList<Instruction> Disassemble(ReadOnlySpan<byte> code, ulong startAddr)
	{
		byte[] array = code.ToArray();
		List<Instruction> list = new List<Instruction>(array.Length / 4);
		using CapstoneArm64Disassembler capstoneArm64Disassembler = CapstoneDisassembler.CreateArm64Disassembler(Arm64DisassembleMode.Arm);
		capstoneArm64Disassembler.EnableInstructionDetails = false;
		int i;
		for (i = 0; i + 4 <= array.Length; i += 4)
		{
			byte[] binaryCode = ((i == 0) ? array : array[i..]);
			Arm64Instruction[] array2 = capstoneArm64Disassembler.Disassemble(binaryCode, (long)startAddr + (long)i);
			foreach (Arm64Instruction arm64Instruction in array2)
			{
				list.Add(new Instruction((ulong)arm64Instruction.Address, arm64Instruction.Bytes, arm64Instruction.Mnemonic, arm64Instruction.Operand));
				i += arm64Instruction.Bytes.Length;
			}
			if (i + 4 > array.Length)
			{
				break;
			}
			uint value = BinaryPrimitives.ReadUInt32LittleEndian(array.AsSpan(i));
			list.Add(new Instruction(startAddr + (ulong)i, array[i..(i + 4)], ".word", $"0x{value:x8}"));
		}
		for (; i < array.Length; i++)
		{
			list.Add(new Instruction(startAddr + (ulong)i, new byte[1] { array[i] }, ".byte", $"0x{array[i]:x2}"));
		}
		return list;
	}

	public static Result<IReadOnlyList<Instruction>> DisassembleRange(BinaryImage image, ulong addr, int size)
	{
		ReadOnlyMemory<byte>? readOnlyMemory = image.ReadAt(addr, size);
		if (!readOnlyMemory.HasValue)
		{
			return Result<IReadOnlyList<Instruction>>.Fail($"Address 0x{addr:X} is not mapped in the file.");
		}
		return Result<IReadOnlyList<Instruction>>.Ok(Disassemble(readOnlyMemory.GetValueOrDefault().Span, addr));
	}

	public static Result<IReadOnlyList<Instruction>> Disassemble(BinaryImage image, Function fn)
	{
		if (fn.Instructions.Count > 0)
		{
			return Result<IReadOnlyList<Instruction>>.Ok(fn.Instructions);
		}
		Result<IReadOnlyList<Instruction>> result = DisassembleRange(image, fn.Addr, (int)Math.Min(fn.Size, 2147483647uL));
		if (!result.IsOk)
		{
			return result;
		}
		fn.Instructions.AddRange(result.Value);
		foreach (Instruction instruction in fn.Instructions)
		{
			if (image.Comments.TryGetValue(instruction.Addr, out string value))
			{
				instruction.Comment = value;
			}
		}
		return Result<IReadOnlyList<Instruction>>.Ok(fn.Instructions);
	}
}
