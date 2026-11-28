using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace CppSpy.Core.Il2Cpp;

public sealed class ApkArchive : IDisposable
{
	private readonly ZipArchive _zip;

	public string Path { get; }

	private ApkArchive(ZipArchive zip, string path)
	{
		_zip = zip;
		Path = path;
	}

	public static bool IsArchivePath(string path)
	{
		if (!path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".aab", StringComparison.OrdinalIgnoreCase))
		{
			return path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	public static Result<ApkArchive> Open(string path)
	{
		try
		{
			return Result<ApkArchive>.Ok(new ApkArchive(ZipFile.OpenRead(path), path));
		}
		catch (Exception ex) when (((ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
			return Result<ApkArchive>.Fail("Cannot open '" + path + "' as an archive: " + ex.Message);
		}
	}

	public IReadOnlyList<string> NativeLibraries()
	{
		return (from e in _zip.Entries
			select e.FullName into n
			where n.EndsWith(".so", StringComparison.OrdinalIgnoreCase) && n.Contains("arm64-v8a", StringComparison.OrdinalIgnoreCase)
			select n).OrderBy<string, string>((string n) => n, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public string? DefaultLibrary()
	{
		IReadOnlyList<string> readOnlyList = NativeLibraries();
		string text = readOnlyList.FirstOrDefault((string l) => l.EndsWith("libil2cpp.so", StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			if (readOnlyList.Count != 1)
			{
				return null;
			}
			text = readOnlyList[0];
		}
		return text;
	}

	public string? MetadataEntry()
	{
		return _zip.Entries.Select((ZipArchiveEntry e) => e.FullName).FirstOrDefault((string n) => n.EndsWith("Metadata/global-metadata.dat", StringComparison.OrdinalIgnoreCase));
	}

	public byte[]? Read(string entryName)
	{
		ZipArchiveEntry entry = _zip.GetEntry(entryName);
		if (entry == null)
		{
			return null;
		}
		using Stream stream = entry.Open();
		byte[] array = new byte[entry.Length];
		int i;
		int num;
		for (i = 0; i < array.Length; i += num)
		{
			num = stream.Read(array, i, array.Length - i);
			if (num <= 0)
			{
				break;
			}
		}
		return (i == array.Length) ? array : array[..i];
	}

	public void Dispose()
	{
		_zip.Dispose();
	}
}
