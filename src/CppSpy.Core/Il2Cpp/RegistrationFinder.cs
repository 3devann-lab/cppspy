using System;
using System.Collections.Generic;
using System.Linq;

namespace CppSpy.Core.Il2Cpp;

public static class RegistrationFinder
{
	public static Result<Il2CppRegistration> Find(BinaryImage image, Il2CppMetadata md)
	{
		PtrReader ptrReader = new PtrReader(image);
		List<Section> list = image.Sections.Where(delegate(Section s)
		{
			bool flag2 = s.IsAlloc && !s.IsExec && s.HasFileData && s.Size >= 64;
			if (flag2)
			{
				bool flag3;
				switch (s.Name)
				{
				case ".eh_frame":
				case ".eh_frame_hdr":
				case ".gcc_except_table":
				case ".dynstr":
				case ".dynsym":
				case ".rodata":
					flag3 = true;
					break;
				default:
					flag3 = false;
					break;
				}
				flag2 = !flag3;
			}
			return flag2;
		}).ToList();
		if (list.Count == 0)
		{
			return Result<Il2CppRegistration>.Fail("The binary has no data sections to search.");
		}
		ulong num = (ulong)md.Types.Length;
		ulong num2 = 0uL;
		foreach (Section item in list)
		{
			for (ulong num3 = Align8(item.Addr); num3 + 128 <= item.Addr + item.Size; num3 += 8)
			{
				if (ptrReader.U64(num3 + 80) == num && ptrReader.U64(num3 + 96) == num)
				{
					ulong num4 = ptrReader.U64(num3 + 48);
					ulong addr = ptrReader.Ptr(num3 + 56);
					if (num4 >= num && num4 <= 5000000 && ptrReader.IsMapped(addr, 8) && ptrReader.IsMapped(ptrReader.Ptr(addr), 16))
					{
						num2 = num3;
						break;
					}
				}
			}
			if (num2 != 0L)
			{
				break;
			}
		}
		if (num2 == 0L)
		{
			return Result<Il2CppRegistration>.Fail("Could not find the IL2CPP metadata registration in this binary. The binary may not match the metadata file (different build), or its Unity version is not supported.");
		}
		HashSet<string> imageNames = md.Images.Select((ImageDef i) => md.GetString(i.NameIndex)).ToHashSet<string>(StringComparer.Ordinal);
		ulong num5 = 0uL;
		List<CodeGenModule> modules = new List<CodeGenModule>();
		foreach (Section item2 in list)
		{
			for (ulong num6 = Align8(item2.Addr); num6 + 16 <= item2.Addr + item2.Size; num6 += 8)
			{
				ulong num7 = ptrReader.U64(num6);
				if (num7 < 1 || num7 > (ulong)((long)md.Images.Length + 8L) || !ptrReader.TryPtr(num6 + 8, out var value) || !ptrReader.IsMapped(value, 8) || !TryModule(ptrReader, value, imageNames, out CodeGenModule module))
				{
					continue;
				}
				List<CodeGenModule> list2 = new List<CodeGenModule> { module };
				bool flag = true;
				for (ulong num8 = 1uL; num8 < num7 && flag; num8++)
				{
					if (!ptrReader.TryPtr(value + num8 * 8, out var value2) || !TryModuleAt(ptrReader, value2, imageNames, out CodeGenModule module2))
					{
						flag = false;
					}
					else
					{
						list2.Add(module2);
					}
				}
				if (flag)
				{
					num5 = num6;
					modules = list2;
					break;
				}
			}
			if (num5 != 0L)
			{
				break;
			}
		}
		if (num5 == 0L)
		{
			return Result<Il2CppRegistration>.Fail("Found the metadata registration but not the code registration (the per-assembly method tables).");
		}
		List<(ulong, long)> list3 = new List<(ulong, long)>();
		for (int num9 = 2; num9 <= 32; num9++)
		{
			ulong num10 = num5 - (ulong)((long)num9 * 8L);
			if (!ptrReader.IsMapped(num10, 16))
			{
				break;
			}
			ulong num11 = ptrReader.U64(num10);
			ulong num12 = ptrReader.Ptr(num10 + 8);
			if (num11 >= 16 && num11 <= 5000000 && ptrReader.IsMapped(num12, 8) && LooksLikeCodeArray(ptrReader, num12, (long)num11))
			{
				list3.Add((num12, (long)num11));
			}
		}
		list3.Sort(((ulong Ptr, long Count) x, (ulong Ptr, long Count) y) => y.Count.CompareTo(x.Count));
		ulong genericMethodPointers = ((list3.Count > 0) ? list3[0].Item1 : 0);
		ulong invokerPointers = ((list3.Count > 1) ? list3[1].Item1 : 0);
		long genericMethodPointersCount = ((list3.Count > 0) ? list3[0].Item2 : 0);
		long invokerPointersCount = ((list3.Count > 1) ? list3[1].Item2 : 0);
		ulong codeRegistration = num5;
		string notes = "";
		ulong num13 = num2;
		return Result<Il2CppRegistration>.Ok(new Il2CppRegistration
		{
			MetadataRegistration = num13,
			CodeRegistration = codeRegistration,
			GenericInstsCount = (long)ptrReader.U64(num13 + 16),
			GenericInsts = ptrReader.Ptr(num13 + 24),
			GenericMethodTableCount = (long)ptrReader.U64(num13 + 32),
			GenericMethodTable = ptrReader.Ptr(num13 + 40),
			TypesCount = (long)ptrReader.U64(num13 + 48),
			Types = ptrReader.Ptr(num13 + 56),
			MethodSpecsCount = (long)ptrReader.U64(num13 + 64),
			MethodSpecs = ptrReader.Ptr(num13 + 72),
			FieldOffsetsCount = (long)ptrReader.U64(num13 + 80),
			FieldOffsets = ptrReader.Ptr(num13 + 88),
			GenericMethodPointers = genericMethodPointers,
			GenericMethodPointersCount = genericMethodPointersCount,
			InvokerPointers = invokerPointers,
			InvokerPointersCount = invokerPointersCount,
			Modules = modules,
			Notes = notes
		});
	}

	private static ulong Align8(ulong a)
	{
		return (a + 7) & 0xFFFFFFFFFFFFFFF8uL;
	}

	private static bool TryModule(PtrReader rd, ulong arrayAddr, HashSet<string> imageNames, out CodeGenModule module)
	{
		module = null;
		if (rd.TryPtr(arrayAddr, out var value))
		{
			return TryModuleAt(rd, value, imageNames, out module);
		}
		return false;
	}

	private static bool TryModuleAt(PtrReader rd, ulong modAddr, HashSet<string> imageNames, out CodeGenModule module)
	{
		module = null;
		if (!rd.IsMapped(modAddr, 24) || !rd.TryPtr(modAddr, out var value))
		{
			return false;
		}
		if (!rd.LooksLikeName(value, out string name) || !imageNames.Contains(name))
		{
			return false;
		}
		module = new CodeGenModule(name, modAddr, rd.U32(modAddr + 8), rd.Ptr(modAddr + 16));
		return true;
	}

	private static bool LooksLikeCodeArray(PtrReader rd, ulong arr, long count)
	{
		int num = 0;
		int num2 = 0;
		for (long num3 = 0L; num3 < Math.Min(count, 64L); num3++)
		{
			ulong addr = arr + (ulong)(num3 * 8);
			if (!rd.IsMapped(addr, 8))
			{
				return false;
			}
			ulong num4 = rd.Ptr(addr);
			if (num4 != 0L)
			{
				num++;
				if (rd.IsExecutable(num4))
				{
					num2++;
				}
			}
		}
		if (num >= 4)
		{
			return num2 * 10 >= num * 9;
		}
		return false;
	}
}
