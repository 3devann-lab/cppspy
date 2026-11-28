using System;
using System.IO;
using System.Security;
using System.Text.Json;
using CppSpy.Core.Licensing;
using Microsoft.Win32;

namespace CppSpy.App.Services;

public static class LicenseStore
{
	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true,
		PropertyNameCaseInsensitive = true
	};

	private static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CPPSpy");

	public static string FilePath => Path.Combine(Dir, "license.json");

	private static string UsernameFilePath => Path.Combine(Dir, "username.txt");

	public static string? LoadRequestedUsername()
	{
		try
		{
			if (File.Exists(UsernameFilePath))
			{
				string text = File.ReadAllText(UsernameFilePath).Trim();
				if (text != null && text.Length > 0)
				{
					return text;
				}
			}
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
		}
		return null;
	}

	public static void SaveRequestedUsername(string username)
	{
		Directory.CreateDirectory(Dir);
		File.WriteAllText(UsernameFilePath, username);
	}

	public static LicenseInfo? Load()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				return JsonSerializer.Deserialize<LicenseInfo>(File.ReadAllText(FilePath), Json);
			}
		}
		catch (Exception ex) when (((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
		}
		return null;
	}

	public static void Save(LicenseInfo license)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
		File.WriteAllText(FilePath, JsonSerializer.Serialize(license, Json));
	}

	public static void Clear()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				File.Delete(FilePath);
			}
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
		}
	}

	public static string CurrentMachineIdHash()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SOFTWARE\\Microsoft\\Cryptography");
			if (registryKey?.GetValue("MachineGuid") is string { Length: >0 } text)
			{
				return MachineId.Hash(text);
			}
		}
		catch (Exception ex) when (((ex is UnauthorizedAccessException || ex is SecurityException) ? 1 : 0) != 0)
		{
		}
		return MachineId.Hash(Environment.MachineName + Environment.UserName);
	}
}
