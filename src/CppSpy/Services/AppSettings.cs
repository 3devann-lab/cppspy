using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace CppSpy.App.Services;

public sealed class AppSettings
{
	private const int MaxRecent = 12;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		WriteIndented = true
	};

	public List<string> Recent { get; set; } = new List<string>();

	public string Theme { get; set; } = "System";

	public double SidebarWidth { get; set; } = 360.0;

	public double XRefWidth { get; set; } = 340.0;

	public bool ShowXRefs { get; set; } = true;

	public double CodeFontSize { get; set; } = 13.0;

	public double WindowWidth { get; set; } = 1500.0;

	public double WindowHeight { get; set; } = 900.0;

	public bool WindowMaximized { get; set; }

	public string? LastFolder { get; set; }

	public static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CPPSpy", "settings.json");

	public static AppSettings Load()
	{
		try
		{
			if (File.Exists(FilePath))
			{
				return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
			}
		}
		catch (Exception ex) when (((ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
		}
		return new AppSettings();
	}

	public void Save()
	{
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
			File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
		}
		catch (Exception ex) when (((ex is IOException || ex is UnauthorizedAccessException) ? 1 : 0) != 0)
		{
		}
	}

	public void AddRecent(string path)
	{
		Recent.RemoveAll((string p) => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
		Recent.Insert(0, path);
		if (Recent.Count > 12)
		{
			Recent.RemoveRange(12, Recent.Count - 12);
		}
		LastFolder = Path.GetDirectoryName(path);
	}
}
