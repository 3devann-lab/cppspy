using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Decompiler;

public sealed class RuntimeRoles
{
	private readonly BinaryImage _image;

	private readonly Dictionary<ulong, RoleInfo> _byTerminal = new Dictionary<ulong, RoleInfo>();

	private readonly ConcurrentDictionary<ulong, ulong> _terminal = new ConcurrentDictionary<ulong, ulong>();

	private static readonly Dictionary<string, RuntimeRole> Known = new Dictionary<string, RuntimeRole>
	{
		["il2cpp_object_new"] = RuntimeRole.ObjectNew,
		["il2cpp_value_box"] = RuntimeRole.Box,
		["il2cpp_object_unbox"] = RuntimeRole.Unbox,
		["mono_object_unbox"] = RuntimeRole.Unbox,
		["il2cpp_runtime_class_init"] = RuntimeRole.ClassInit,
		["il2cpp_raise_exception"] = RuntimeRole.Throw,
		["il2cpp_array_new_specific"] = RuntimeRole.ArrayNew,
		["il2cpp_array_new"] = RuntimeRole.ArrayNewElement,
		["il2cpp_string_new"] = RuntimeRole.StringNew,
		["il2cpp_string_new_len"] = RuntimeRole.StringNew,
		["il2cpp_string_new_utf16"] = RuntimeRole.StringNew,
		["il2cpp_gc_wbarrier_set_field"] = RuntimeRole.WriteBarrier,
		["il2cpp_type_get_object"] = RuntimeRole.TypeGetObject,
		["il2cpp_resolve_icall"] = RuntimeRole.ResolveIcall
	};

	public int Count => _byTerminal.Count;

	public RuntimeRoles(BinaryImage image)
	{
		_image = image;
		foreach (Symbol export in image.Exports)
		{
			if (export.Size == 0L || export.Size > 96)
			{
				continue;
			}
			Section section = image.SectionAt(export.Addr);
			if ((object)section == null || !section.IsExec || (!export.Name.StartsWith("il2cpp_", StringComparison.Ordinal) && !export.Name.StartsWith("mono_", StringComparison.Ordinal)))
			{
				continue;
			}
			ulong num = ExportTarget(export.Addr, (int)export.Size);
			if (num != 0L)
			{
				ulong key = Terminal(num);
				RuntimeRole value;
				RuntimeRole runtimeRole = (Known.TryGetValue(export.Name, out value) ? value : RuntimeRole.Other);
				if (!_byTerminal.TryGetValue(key, out RoleInfo value2) || (value2.Role == RuntimeRole.Other && runtimeRole != RuntimeRole.Other))
				{
					_byTerminal[key] = new RoleInfo(runtimeRole, export.Name);
				}
			}
		}
	}

	public RoleInfo? Lookup(ulong addr)
	{
		ulong orAdd = _terminal.GetOrAdd(addr, Terminal);
		return _byTerminal.GetValueOrDefault(orAdd);
	}

	public RuntimeRole RoleOf(ulong addr)
	{
		return Lookup(addr)?.Role ?? RuntimeRole.None;
	}

	private ulong ExportTarget(ulong addr, int size)
	{
		ReadOnlyMemory<byte>? readOnlyMemory = _image.ReadAt(addr, size);
		if (readOnlyMemory.HasValue)
		{
			ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
			for (int i = 0; i + 4 <= valueOrDefault.Length; i += 4)
			{
				uint w = BinaryPrimitives.ReadUInt32LittleEndian(valueOrDefault.Span.Slice(i));
				if (A64.IsB(w) || A64.IsBl(w))
				{
					return A64.BranchTarget(addr + (ulong)i, w).GetValueOrDefault();
				}
				if (A64.IsRet(w))
				{
					return 0uL;
				}
			}
			return 0uL;
		}
		return 0uL;
	}

	private static bool IsPlainMove(uint w)
	{
		return (w & 0x7FE0FFE0) == 704644064;
	}

	public ulong Terminal(ulong addr)
	{
		int num = 0;
		while (num < 8)
		{
			ReadOnlyMemory<byte>? readOnlyMemory = _image.ReadAt(addr, 8);
			if (readOnlyMemory.HasValue)
			{
				ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
				if (valueOrDefault.Length >= 4)
				{
					uint w = BinaryPrimitives.ReadUInt32LittleEndian(valueOrDefault.Span);
					ulong num2 = addr;
					for (int i = 0; i < 3; i++)
					{
						if (!A64.IsBtiOrHint(w) && !IsPlainMove(w))
						{
							break;
						}
						readOnlyMemory = _image.ReadAt(num2 + 4, 4);
						if (!readOnlyMemory.HasValue)
						{
							break;
						}
						ReadOnlyMemory<byte> valueOrDefault2 = readOnlyMemory.GetValueOrDefault();
						if (valueOrDefault2.Length != 4)
						{
							break;
						}
						num2 += 4;
						w = BinaryPrimitives.ReadUInt32LittleEndian(valueOrDefault2.Span);
					}
					if (!A64.IsB(w))
					{
						return addr;
					}
					ulong? num3 = A64.BranchTarget(num2, w);
					if (!num3.HasValue)
					{
						return addr;
					}
					addr = num3.Value;
					num++;
					continue;
				}
			}
			return addr;
		}
		return addr;
	}
}
