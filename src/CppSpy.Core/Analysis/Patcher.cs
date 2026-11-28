using System;
using System.IO;
using System.Linq;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Analysis;

public static class Patcher
{
	public static Result<Patch> Apply(BinaryImage image, long offset, byte[] bytes)
	{
		return ApplyRaw(image, offset, bytes, record: true);
	}

	internal static Result<Patch> ApplyRaw(BinaryImage image, long offset, byte[] bytes, bool record)
	{
		if (bytes.Length == 0)
		{
			return Result<Patch>.Fail("Nothing to write.");
		}
		if (offset < 0 || offset + bytes.Length > image.Raw.Length)
		{
			return Result<Patch>.Fail($"Patch at file offset 0x{offset:X} (+{bytes.Length}) is outside the file.");
		}
		byte[] original = image.Raw.AsSpan((int)offset, bytes.Length).ToArray();
		Patch patch = image.Patches.FirstOrDefault((Patch p) => p.Offset == offset && p.Replacement.Length == bytes.Length);
		if ((object)patch != null)
		{
			original = patch.Original;
		}
		bytes.CopyTo(image.Raw, (int)offset);
		Patch patch2 = new Patch(offset, original, (byte[])bytes.Clone());
		if (record)
		{
			image.Patches.RemoveAll((Patch p) => p.Offset == offset);
			image.Patches.Add(patch2);
		}
		Invalidate(image, offset, bytes.Length);
		return Result<Patch>.Ok(patch2);
	}

	public static Result<bool> Revert(BinaryImage image, Patch patch)
	{
		Result<Patch> result = ApplyRaw(image, patch.Offset, patch.Original, record: false);
		if (!result.IsOk)
		{
			return Result<bool>.Fail(result.Error);
		}
		image.Patches.RemoveAll((Patch p) => p.Offset == patch.Offset);
		return Result<bool>.Ok(value: true);
	}

	public static Result<Patch> PatchAssembly(BinaryImage image, ulong addr, string assembly)
	{
		Result<byte[]> result = Arm64Assembler.Assemble(assembly, addr);
		if (!result.IsOk)
		{
			return Result<Patch>.Fail(result.Error);
		}
		ulong? num = image.VaddrToOffset(addr);
		if (num.HasValue)
		{
			ulong valueOrDefault = num.GetValueOrDefault();
			return Apply(image, (long)valueOrDefault, result.Value);
		}
		return Result<Patch>.Fail($"Address 0x{addr:X} is not mapped in the file.");
	}

	public static Result<bool> Export(BinaryImage image, string path)
	{
		try
		{
			File.WriteAllBytes(path, image.Raw);
			return Result<bool>.Ok(value: true);
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			return Result<bool>.Fail("Cannot write '" + path + "': " + ex.Message);
		}
	}

	private static void Invalidate(BinaryImage image, long offset, int length)
	{
		ulong? num = image.OffsetToVaddr((ulong)offset);
		if (!num.HasValue)
		{
			return;
		}
		ulong num2 = num.Value + (ulong)length;
		foreach (Function function in image.Functions)
		{
			if (function.Addr < num2 && function.End > num.Value)
			{
				function.Instructions.Clear();
				function.BasicBlocks.Clear();
				function.PseudoC = null;
			}
		}
	}
}
