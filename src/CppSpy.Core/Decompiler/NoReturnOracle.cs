using System;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Collections.Generic;
using CppSpy.Core.Arch;

namespace CppSpy.Core.Decompiler;

public sealed class NoReturnOracle : ILiftContext
{
	private readonly BinaryImage _image;

	private readonly RuntimeRoles? _roles;

	private readonly ConcurrentDictionary<ulong, bool> _memo = new ConcurrentDictionary<ulong, bool>();

	private const int MaxBytes = 2048;

	private static readonly HashSet<string> NoReturnImports = new HashSet<string>(StringComparer.Ordinal)
	{
		"abort", "__cxa_throw", "_Unwind_Resume", "__cxa_rethrow", "exit", "_exit", "__stack_chk_fail", "__assert2", "__assert", "__cxa_pure_virtual",
		"__cxa_bad_cast", "__cxa_bad_typeid", "longjmp", "siglongjmp", "pthread_exit", "__android_log_assert", "_ZSt9terminatev", "__cxa_call_unexpected", "__cxa_throw_bad_array_new_length", "_ZSt17__throw_bad_allocv",
		"quick_exit", "_Exit", "__fortify_fatal", "__libc_fatal", "__cxa_end_cleanup"
	};

	public NoReturnOracle(BinaryImage image, RuntimeRoles? roles = null)
	{
		_image = image;
		_roles = roles;
	}

	public bool IsFunctionStart(ulong addr)
	{
		Function function = _image.FunctionAt(addr);
		if (function != null)
		{
			return function.Addr == addr;
		}
		return false;
	}

	public bool IsNoReturn(ulong addr)
	{
		return IsNoReturn(addr, 0);
	}

	private bool IsNoReturn(ulong addr, int depth)
	{
		if (_memo.TryGetValue(addr, out var value))
		{
			return value;
		}
		if (depth > 10)
		{
			return false;
		}
		_memo[addr] = false;
		bool flag = Analyze(addr, depth);
		_memo[addr] = flag;
		return flag;
	}

	private bool Analyze(ulong addr, int depth)
	{
		RoleInfo roleInfo = _roles?.Lookup(addr);
		if ((object)roleInfo != null && roleInfo.Role == RuntimeRole.Throw)
		{
			return true;
		}
		Function function = _image.FunctionAt(addr);
		if (function != null && function.IsPlt)
		{
			HashSet<string> noReturnImports = NoReturnImports;
			string item;
			if (!function.Name.EndsWith("@plt", StringComparison.Ordinal))
			{
				item = function.Name;
			}
			else
			{
				string name = function.Name;
				item = name.Substring(0, name.Length - 4);
			}
			return noReturnImports.Contains(item);
		}
		foreach (Symbol import in _image.Imports)
		{
			if (import.PltAddr == addr)
			{
				return NoReturnImports.Contains(import.Name);
			}
		}
		ulong num = ((function != null && function.Addr == addr && function.Size != 0) ? function.Size : 0);
		if (num == 0L || num > 2048)
		{
			return false;
		}
		ReadOnlyMemory<byte>? readOnlyMemory = _image.ReadAt(addr, (int)num);
		if (readOnlyMemory.HasValue)
		{
			ReadOnlyMemory<byte> valueOrDefault = readOnlyMemory.GetValueOrDefault();
			ulong num2 = addr + (ulong)(valueOrDefault.Length & -4);
			Stack<ulong> stack = new Stack<ulong>();
			HashSet<ulong> hashSet = new HashSet<ulong>();
			stack.Push(addr);
			while (stack.Count > 0)
			{
				ulong num3 = stack.Pop();
				while (true)
				{
					if (num3 < addr || num3 >= num2)
					{
						return false;
					}
					if (!hashSet.Add(num3))
					{
						break;
					}
					uint num4 = BinaryPrimitives.ReadUInt32LittleEndian(valueOrDefault.Span.Slice((int)(num3 - addr)));
					if (A64.IsRet(num4) || A64.IsBr(num4))
					{
						return false;
					}
					if ((num4 & 0xFFE0001Fu) == 3558866944u)
					{
						break;
					}
					if (A64.IsB(num4))
					{
						ulong value = A64.BranchTarget(num3, num4).Value;
						if (value >= addr && value < num2)
						{
							num3 = value;
							continue;
						}
						if (IsNoReturn(value, depth + 1))
						{
							break;
						}
						return false;
					}
					if (A64.IsBCond(num4) || A64.IsCbzCbnz(num4) || A64.IsTbzTbnz(num4))
					{
						stack.Push(A64.BranchTarget(num3, num4).Value);
						num3 += 4;
						continue;
					}
					if (A64.IsBl(num4))
					{
						ulong value2 = A64.BranchTarget(num3, num4).Value;
						if (IsNoReturn(value2, depth + 1))
						{
							break;
						}
					}
					num3 += 4;
				}
			}
			return hashSet.Count > 0;
		}
		return false;
	}
}
