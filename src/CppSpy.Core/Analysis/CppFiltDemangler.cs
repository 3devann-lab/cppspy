using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;

namespace CppSpy.Core.Analysis;

public sealed class CppFiltDemangler : IDemangler
{
	private readonly string _tool;

	public CppFiltDemangler(string toolPath)
	{
		_tool = toolPath;
	}

	public static CppFiltDemangler? TryCreate()
	{
		string[] array = new string[3] { "c++filt", "llvm-cxxfilt", "aarch64-linux-android-c++filt" };
		for (int i = 0; i < array.Length; i++)
		{
			string text = FindOnPath(array[i]);
			if (text != null)
			{
				return new CppFiltDemangler(text);
			}
		}
		return null;
	}

	public IReadOnlyList<string?> Demangle(IReadOnlyList<string> names)
	{
		string[] array = new string[names.Count];
		List<int> indexes = new List<int>();
		for (int i = 0; i < names.Count; i++)
		{
			if (names[i].StartsWith("_Z", StringComparison.Ordinal))
			{
				indexes.Add(i);
			}
		}
		if (indexes.Count == 0)
		{
			return array;
		}
		try
		{
			ProcessStartInfo startInfo = new ProcessStartInfo(_tool)
			{
				RedirectStandardInput = true,
				RedirectStandardOutput = true,
				RedirectStandardError = true,
				UseShellExecute = false,
				CreateNoWindow = true,
				StandardOutputEncoding = Encoding.UTF8
			};
			Process proc = Process.Start(startInfo);
			try
			{
				if (proc == null)
				{
					return array;
				}
				Task task = Task.Run(delegate
				{
					foreach (int item in indexes)
					{
						proc.StandardInput.WriteLine(names[item]);
					}
					proc.StandardInput.Close();
				});
				Task<string> task2 = proc.StandardError.ReadToEndAsync();
				List<string> list = new List<string>(indexes.Count);
				while (true)
				{
					string text = proc.StandardOutput.ReadLine();
					if (text == null)
					{
						break;
					}
					list.Add(text);
				}
				task.Wait();
				proc.WaitForExit();
				_ = task2.Result;
				if (list.Count != indexes.Count)
				{
					return array;
				}
				for (int num = 0; num < indexes.Count; num++)
				{
					if (list[num] != names[indexes[num]])
					{
						array[indexes[num]] = list[num];
					}
				}
			}
			finally
			{
				if (proc != null)
				{
					((IDisposable)proc).Dispose();
				}
			}
		}
		catch (Exception ex) when (((ex is IOException || ex is Win32Exception || ex is InvalidOperationException) ? 1 : 0) != 0)
		{
		}
		return array;
	}

	private static string? FindOnPath(string tool)
	{
		string[] array = ((!OperatingSystem.IsWindows()) ? new string[1] { "" } : new string[3] { ".exe", ".cmd", "" });
		string[] array2 = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
		foreach (string text in array2)
		{
			string[] array3 = array;
			foreach (string text2 in array3)
			{
				try
				{
					string text3 = Path.Combine(text.Trim('"'), tool + text2);
					if (File.Exists(text3))
					{
						return text3;
					}
				}
				catch (ArgumentException)
				{
				}
			}
		}
		return null;
	}
}
