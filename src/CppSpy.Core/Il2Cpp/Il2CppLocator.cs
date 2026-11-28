using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace CppSpy.Core.Il2Cpp;

public static class Il2CppLocator
{
	public const string ApkMetadataEntry = "assets/bin/Data/Managed/Metadata/global-metadata.dat";

	public static bool LooksLikeIl2Cpp(BinaryImage image)
	{
		if (!image.Exports.Any(delegate(Symbol e)
		{
			switch (e.Name)
			{
			case "il2cpp_init":
			case "il2cpp_domain_get":
			case "il2cpp_runtime_invoke":
				return true;
			default:
				return false;
			}
		}))
		{
			return Path.GetFileName(image.Path).StartsWith("libil2cpp", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static bool LooksLikeIl2CppName(string path)
	{
		return Path.GetFileName(path).StartsWith("libil2cpp", StringComparison.OrdinalIgnoreCase);
	}

	public static IEnumerable<string> CandidatePaths(string binaryPath)
	{
		string dir = Path.GetDirectoryName(binaryPath);
		if (dir != null)
		{
			yield return Path.Combine(dir, "global-metadata.dat");
			string cur = dir;
			int up = 0;
			while (up < 4 && cur != null)
			{
				yield return Path.Combine(cur, "assets", "bin", "Data", "Managed", "Metadata", "global-metadata.dat");
				yield return Path.Combine(cur, "global-metadata.dat");
				up++;
				cur = Path.GetDirectoryName(cur);
			}
		}
	}

	public static string? FindMetadata(string binaryPath)
	{
		return CandidatePaths(binaryPath).FirstOrDefault(File.Exists);
	}
}
